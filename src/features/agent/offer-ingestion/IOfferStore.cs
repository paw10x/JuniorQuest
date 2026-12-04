namespace JuniorQuest.OfferIngestion;

// Firebase SQL Connect implementation lives in src/data/database.
public interface IOfferStore
{
    /// <summary>Inserts an offer or updates the existing offer with the same ID.</summary>
    Task UpsertAsync(JobOffer offer, CancellationToken cancellationToken = default);
}
