namespace JuniorQuest.OfferIngestion;

internal static class OfferUrl
{
    public static string? Normalize(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") || uri.IsLoopback ||
            !string.IsNullOrEmpty(uri.UserInfo)) return null;

        return new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
    }
}
