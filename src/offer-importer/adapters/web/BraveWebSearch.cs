using System.Net;
using System.Text.Json;
using JuniorQuest.OfferIngestion.Tools;

namespace JuniorQuest.OfferImporter.Adapters.Web;

/// <summary>Finds candidate URLs; reading pages and extracting offers happen separately.</summary>
internal sealed class BraveWebSearch : IWebSearch
{
    private readonly HttpClient client;
    private readonly string apiKey;
    private readonly TimeSpan requestTimeout;
    private readonly int resultCount;

    // The caller owns and reuses HttpClient. Keep credentials out of source control.
    public BraveWebSearch(HttpClient client, string apiKey, int resultCount = 10,
        TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        if (apiKey.Contains('\r') || apiKey.Contains('\n'))
            throw new ArgumentException("API key must not contain newlines.", nameof(apiKey));

        if (resultCount is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(resultCount), "Use 1–20 results.");
        var timeout = requestTimeout ?? TimeSpan.FromSeconds(30);

        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        this.client = client;
        this.apiKey = apiKey;
        this.resultCount = resultCount;
        this.requestTimeout = timeout;
    }

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        query = query.Trim();

        if (query.Length > 400 || query.Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries).Length > 50)
            throw new HttpRequestException("Search query exceFeds the supported limit of 400 characters or 50 words.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(requestTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.search.brave.com/res/v1/web/search?q=" +
            Uri.EscapeDataString(query) + $"&count={resultCount}&text_decorations=false&result_filter=web");
        request.Headers.Add("X-Subscription-Token", apiKey);
        request.Headers.Accept.ParseAdd("application/json");

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            response.EnsureSuccessStatusCode();

            // Bound buffering before parsing an external provider response.
            await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, timeout.Token);
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);

            if (!json.RootElement.TryGetProperty("web", out var web) || web.ValueKind == JsonValueKind.Null)
                return Array.Empty<WebSearchResult>();

            if (web.ValueKind != JsonValueKind.Object)
                throw new HttpRequestException("Search provider returned an invalid web result.");

            if (!web.TryGetProperty("results", out var results))
                return Array.Empty<WebSearchResult>();

            if (results.ValueKind != JsonValueKind.Array)
                throw new HttpRequestException("Search provider returned an invalid results list.");

            var found = new List<WebSearchResult>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in results.EnumerateArray())
            {
                var url = Field(item, "url");

                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                    uri.Scheme is not ("http" or "https") || uri.IsLoopback ||
                    !string.IsNullOrEmpty(uri.UserInfo) || !seen.Add(uri.AbsoluteUri)) continue;
                found.Add(new WebSearchResult(WebUtility.HtmlDecode(Field(item, "title")),
                    uri.AbsoluteUri, WebUtility.HtmlDecode(Field(item, "description"))));

                if (found.Count >= resultCount) break;
            }

            return found;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("Search request timed out.", ex);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("Search provider returned invalid JSON.", ex);
        }
    }

    private static string Field(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var field) &&
        field.ValueKind == JsonValueKind.String ? field.GetString()! : "";
}
