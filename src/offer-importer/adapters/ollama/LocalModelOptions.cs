namespace JuniorQuest.OfferImporter.Adapters.Ollama;

/// <summary>Settings for the local model used by the importer.</summary>
internal sealed record LocalModelOptions
{
    public string Model { get; init; } = "qwen3:4b";

    public Uri Endpoint { get; init; } = new("http://localhost:11434"); // Ollama default

    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromMinutes(5);

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Model))
            throw new ArgumentException("A local model name is required.", nameof(Model));

        if (Endpoint is null || !Endpoint.IsAbsoluteUri || !Endpoint.IsLoopback ||
            (Endpoint.Scheme != Uri.UriSchemeHttp && Endpoint.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("The model endpoint must be an HTTP(S) loopback address.", nameof(Endpoint));

        if (RequestTimeout <= TimeSpan.Zero || RequestTimeout.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(RequestTimeout));
    }
}
