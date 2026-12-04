using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JuniorQuest.OfferImporter.Adapters.Ollama;

internal sealed class OllamaClient
{
    private readonly HttpClient http;
    private readonly LocalModelOptions options;

    public OllamaClient(HttpClient http, LocalModelOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        this.http = http;
        this.options = options ?? new LocalModelOptions();
        this.options.Validate();
    }

    public async Task<string> ChatAsync(IReadOnlyList<object> messages, JsonNode format,
        string operation, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.RequestTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Endpoint, "/api/chat"))
        {
            Content = JsonContent.Create(new
            {
                model = options.Model,
                messages,
                stream = false,
                think = false,
                format,
                options = new { temperature = 0 }
            })
        };

        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();

            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);

            var root = document.RootElement;

            if (!root.TryGetProperty("done", out var done) || done.ValueKind != JsonValueKind.True ||
                root.TryGetProperty("done_reason", out var reason) && reason.GetString() == "length")
                throw new InvalidOperationException($"Ollama did not complete the {operation} response.");

            if (!root.TryGetProperty("message", out var reply) ||
                !reply.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new InvalidOperationException($"Ollama returned no {operation} response content.");

            return content.GetString()!;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The local Ollama {operation} request timed out.", exception);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"Ollama returned an invalid structured {operation} result.", exception);
        }
    }
}
