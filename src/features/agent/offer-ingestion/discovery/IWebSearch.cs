namespace JuniorQuest.OfferIngestion.Tools;

/// <summary>Searches for candidate pages, returning links and snippets rather than full page content.</summary>
public interface IWebSearch
{
    Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken = default);
}

public sealed record WebSearchResult(string Title, string Url, string Snippet);
