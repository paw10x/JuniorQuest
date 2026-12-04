using System.Runtime.CompilerServices;
using System.Text.Json;
using JuniorQuest.OfferIngestion.Tools;

namespace JuniorQuest.OfferIngestion;

/// <summary>Runs bounded AI-driven navigation and yields already-read posting pages.</summary>
public sealed class OfferFinder
{
    private readonly IOfferDiscoveryModel model;
    private readonly IWebSearch search;
    private readonly IWebPageReader reader;
    private readonly string prompt;

    public OfferFinder(IOfferDiscoveryModel model, IWebSearch search, IWebPageReader reader,
        string? systemPrompt = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(reader);

        this.model = model;
        this.search = search;
        this.reader = reader;

        prompt = systemPrompt ?? File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "prompts", "offer-discovery.md"));
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
    }

    public async IAsyncEnumerable<WebPage> FindAsync(OfferDiscoveryOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        options = options.Snapshot();

        var messages = new List<DiscoveryMessage>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        var pages = new Dictionary<string, WebPage>(StringComparer.Ordinal);
        var emitted = new HashSet<string>(StringComparer.Ordinal);

        int searches = 0, reads = 0;

        Add("user", new { options });

        for (int turn = 0; turn < options.MaxModelTurnsPerRun; turn++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var action = await model.NextAsync(prompt, messages.ToArray(), cancellationToken)
                ?? throw new InvalidOperationException("Missing discovery action.");

            cancellationToken.ThrowIfCancellationRequested();

            Add("assistant", new { action = action.GetType().Name,
                arguments = JsonSerializer.SerializeToElement(action, action.GetType()) });

            switch (action)
            {
                case FinishDiscovery:
                    yield break;

                case SearchWeb request:
                    if (searches >= options.MaxSearchesPerRun || string.IsNullOrWhiteSpace(request.Query))
                    {
                        Add("tool", new { error = "Search budget exhausted or query blank." });
                        break;
                    }

                    searches++;

                    try
                    {
                        var results = (await search.SearchAsync(request.Query, cancellationToken))
                            .Take(20).Where(result => OfferUrl.Normalize(result.Url) is not null).ToArray();

                        foreach (var result in results) known.Add(OfferUrl.Normalize(result.Url)!);

                        Add("tool", new { results, searchesRemaining = options.MaxSearchesPerRun - searches });
                    }
                    catch (HttpRequestException)
                    {
                        Add("tool", new { error = "Search failed; try another query or finish." });
                    }
                    break;

                case ReadPage request:
                    var url = OfferUrl.Normalize(request.Url);

                    if (url is null || !known.Contains(url))
                    {
                        Add("tool", new { error = "Read only URLs found in search results or page links." });
                        break;
                    }

                    if (pages.ContainsKey(url))
                    {
                        Add("tool", new { url, alreadyRead = true });
                        break;
                    }

                    if (reads >= options.MaxPageReadsPerRun)
                    {
                        Add("tool", new { error = "Page-read budget exhausted." });
                        break;
                    }

                    reads++;

                    try
                    {
                        var page = await reader.ReadAsync(url, cancellationToken);
                        var finalUrl = OfferUrl.Normalize(page.Url);

                        if (finalUrl is null || string.IsNullOrWhiteSpace(page.Text))
                        {
                            Add("tool", new { error = "No readable page content." });
                            break;
                        }

                        page = page with { Url = finalUrl };

                        // Keep the full page for extraction; bound only discovery observations.
                        pages[url] = page;
                        pages[finalUrl] = page;
                        known.Add(finalUrl);

                        var links = page.Links.Take(100)
                            .Where(link => OfferUrl.Normalize(link.Url) is not null).ToArray();

                        foreach (var link in links) known.Add(OfferUrl.Normalize(link.Url)!);

                        Add("tool", new { url = finalUrl, text = page.Text[..Math.Min(page.Text.Length, 30000)],
                            links, readsRemaining = options.MaxPageReadsPerRun - reads });
                    }
                    catch (HttpRequestException)
                    {
                        Add("tool", new { error = "Page read failed; try another known URL or finish." });
                    }
                    break;

                case FoundPosting request:
                    var postingUrl = OfferUrl.Normalize(request.Url);

                    if (postingUrl is null || !pages.TryGetValue(postingUrl, out var posting))
                    {
                        Add("tool", new { error = "Read the individual posting before submitting its URL." });
                        break;
                    }

                    bool added = emitted.Add(posting.Url);
                    Add("tool", new { accepted = added, duplicate = !added });

                    if (!added) break;

                    yield return posting;

                    if (emitted.Count >= options.MaxOffersPerRun) yield break;
                    break;

                default:
                    throw new InvalidOperationException("Unsupported discovery action.");
            }
        }

        void Add(string role, object content) =>
            messages.Add(new DiscoveryMessage(role, JsonSerializer.Serialize(content)));
    }
}
