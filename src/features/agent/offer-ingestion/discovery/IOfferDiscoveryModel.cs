namespace JuniorQuest.OfferIngestion;

/// <summary>Chooses the next discovery action; never executes tools.</summary>
public interface IOfferDiscoveryModel
{
    Task<DiscoveryAction> NextAsync(string prompt, IReadOnlyList<DiscoveryMessage> messages,
        CancellationToken cancellationToken = default);
}

public sealed record DiscoveryMessage(string Role, string Content);
public abstract record DiscoveryAction;
public sealed record SearchWeb(string Query) : DiscoveryAction;
public sealed record ReadPage(string Url) : DiscoveryAction;
public sealed record FoundPosting(string Url) : DiscoveryAction;
public sealed record FinishDiscovery : DiscoveryAction;
