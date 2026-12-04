using JuniorQuest.OfferIngestion.Tools;

namespace JuniorQuest.OfferIngestion;

/// <summary>Coordinates finding, reading, extraction, conversion and persistence.</summary>
public sealed class OfferIngestionService
{
    private readonly IOfferExtractor extractor;
    private readonly JobOfferFactory factory;
    private readonly IOfferStore store;
    private readonly OfferDiscoveryOptions options;

    public OfferIngestionService(IOfferExtractor extractor, IOfferStore store, OfferDiscoveryOptions options,
        TimeProvider? clock = null)
    {
        this.extractor = extractor;
        this.store = store;
        this.options = options.Snapshot();
        factory = new JobOfferFactory(this.options, clock);
    }

    public async Task<IReadOnlyList<JobOffer>> RunAsync(OfferFinder finder, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var saved = new List<JobOffer>();

        await foreach (var page in finder.FindAsync(options, cancellationToken))
        {
            var (offer, _) = await ImportPageAsync(page, cancellationToken);
            if (offer is not null)
                saved.Add(offer);
        }

        return saved.ToArray();
    }

    public async Task<(JobOffer? Offer, string? RejectionReason)> ImportPageAsync(
        WebPage page, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var details = await extractor.ExtractAsync(page, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (details is null)
            return (null, "The model did not return a job offer for this page.");

        if (factory.Create(details, page.Url) is not { } offer)
            return (null, "The extracted offer failed validation.");

        await store.UpsertAsync(offer, cancellationToken);
        return (offer, null);
    }
}
