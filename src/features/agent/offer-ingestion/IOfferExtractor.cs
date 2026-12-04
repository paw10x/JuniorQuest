using JuniorQuest.OfferIngestion.Tools;

namespace JuniorQuest.OfferIngestion;

public interface IOfferExtractor
{
    /// <summary>Returns source facts with no ID or discovery time. Returns null for non-postings
    /// or postings outside the location scope (including remote restrictions).</summary>
    Task<JobOffer?> ExtractAsync(WebPage page, OfferDiscoveryOptions scope,
        CancellationToken cancellationToken = default);
}
