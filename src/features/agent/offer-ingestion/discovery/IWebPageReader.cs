namespace JuniorQuest.OfferIngestion.Tools;

/// <summary>
/// Reads public web pages. Implementations must block private/local network
/// addresses, including after DNS resolution and redirects, and bound response sizes.
/// </summary>
public interface IWebPageReader
{
    Task<WebPage> ReadAsync(string url, CancellationToken cancellationToken = default);
}

/// <param name="Url">The final URL after any redirects.</param>
public sealed record WebPage(string Url, string Text, IReadOnlyList<WebPageLink> Links);

public sealed record WebPageLink(string Title, string Url);
