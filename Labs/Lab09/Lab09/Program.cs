using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Encodings.Web;
using Npgsql;

const string connectionString =
    "Host=127.0.0.1;Port=5433;Database=rozmowy;" +
    "Username=lab;Password=lab_local_password";
const float minimumScore = 0.5f;
const string answerModel = "qwen3:1.7b";

Console.Write("Fraza do wyszukania: ");
var phrase = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(phrase))
{
    Console.WriteLine("Wpisz frazę do wyszukania.");
    return;
}

try
{
    await using var dataSource = NpgsqlDataSource.Create(connectionString);
    var fragments = await ReadFragmentsAsync(dataSource);
    const string missingInformation = "W znalezionych rozmowach brakuje informacji potrzebnych do odpowiedzi.";
    if (fragments.Count == 0)
    {
        Console.WriteLine("W bazie nie ma transkrypcji do przeszukania.");
        return;
    }

    using var ollama = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:11434") };
    var query = $"Instruct: Retrieve customer call excerpts relevant to the search query.\nQuery: {phrase}";
    var input = fragments.Select(fragment => fragment.Text).Prepend(query).ToArray();
    var embeddings = await EmbedAsync(ollama, input);
    var results = fragments
        .Select((fragment, index) => (
            Fragment: fragment,
            // Ollama normalizuje wektory, więc iloczyn skalarny daje podobieństwo cosinusowe.
            Score: DotProduct(embeddings[0], embeddings[index + 1])))
        .Where(result => result.Score >= minimumScore)
        .OrderByDescending(result => result.Score)
        .DistinctBy(result => result.Fragment.CallId)
        .ToArray();

    if (results.Length == 0)
    {
        Console.WriteLine("Nie znaleziono rozmów pasujących do frazy.");
        return;
    }

    foreach (var (fragment, score) in results)
    {
        Console.WriteLine($"{fragment.CallId} | {fragment.CallDate:yyyy-MM-dd} | {fragment.ClientName} | {score:F3}");
        Console.WriteLine(fragment.Text);
        Console.WriteLine();
    }

    Console.Write("Pytanie do znalezionych rozmów (Enter kończy): ");
    var question = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(question))
        return;

    var candidates = results.Select(result => result.Fragment).ToArray();
    var answer = await AnswerAsync(ollama, question, candidates);
    if (answer is null)
    {
        Console.WriteLine(missingInformation);
        return;
    }

    Console.WriteLine($"„{answer.Quote}”");
    Console.WriteLine($"Wniosek: {answer.Answer}");
    Console.WriteLine("Źródła");
    foreach (var sourceId in answer.SourceIds.Distinct())
    {
        var source = candidates.First(candidate => candidate.CallId == sourceId);
        Console.WriteLine($"- {source.CallId} | {source.CallDate:yyyy-MM-dd} | {source.ClientName}");
    }
}
catch (NpgsqlException error)
{
    Console.Error.WriteLine($"Błąd PostgreSQL: {error.Message}");
    Environment.ExitCode = 1;
}
catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
{
    Console.Error.WriteLine($"Błąd Ollama: {error.Message}");
    Environment.ExitCode = 1;
}

static async Task<List<CallFragment>> ReadFragmentsAsync(NpgsqlDataSource dataSource)
{
    const string sql = """
        SELECT call_id, call_date,
               coalesce(client_name, 'Nieprzypisany numer'), transcript
        FROM calls_with_clients
        ORDER BY call_date DESC, call_id;
        """;

    await using var command = dataSource.CreateCommand(sql);
    await using var reader = await command.ExecuteReaderAsync();
    var fragments = new List<CallFragment>();

    while (await reader.ReadAsync())
    {
        var callId = reader.GetString(0);
        var callDate = reader.GetFieldValue<DateOnly>(1);
        var clientName = reader.GetString(2);
        var transcript = reader.GetString(3);
        var lines = transcript
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Trzy wypowiedzi z jedną wspólną między sąsiednimi fragmentami.
        for (var start = 0; start < lines.Length; start += 2)
        {
            var end = Math.Min(start + 3, lines.Length);
            var text = string.Join(Environment.NewLine, lines[start..end]);
            fragments.Add(new CallFragment(callId, callDate, clientName, text, transcript));

            if (end == lines.Length)
                break;
        }
    }

    return fragments;
}

static async Task<float[][]> EmbedAsync(HttpClient ollama, string[] input)
{
    using var response = await ollama.PostAsJsonAsync(
        "/api/embed", new { model = "qwen3-embedding:0.6b", input });
    if (!response.IsSuccessStatusCode)
        throw new HttpRequestException(await response.Content.ReadAsStringAsync());

    var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>();
    if (result?.Embeddings is not { Length: > 0 } embeddings ||
        embeddings.Length != input.Length ||
        embeddings[0] is not { Length: > 0 } query ||
        embeddings.Any(vector => vector is null || vector.Length != query.Length))
    {
        throw new InvalidDataException("Ollama zwróciła nieprawidłowe embeddingi.");
    }

    return embeddings;
}

static async Task<GroundedAnswer?> AnswerAsync(HttpClient ollama, string question, CallFragment[] candidates)
{
    const string instructions = """
        Odpowiedz po polsku na pytanie z pola question. Traktuj pole calls jako materiał źródłowy.
        Oprzyj każde twierdzenie na treści rozmów i przypisz fakty właściwym osobom lub zdarzeniom.
        Uwzględnij wszystkie ustalenia potrzebne do odpowiedzi w zakresie pytania.
        Gdy źródła pozwalają odpowiedzieć częściowo, podaj potwierdzone fakty i wskaż, czego brakuje.
        Brak informacji w rozmowach nie rozstrzyga pytania w żadną stronę.

        W quote podaj dosłowny fragment transkrypcji bezpośrednio wspierający wniosek.
        W answer podaj zwięzły wniosek. Identyfikatory rozmów użytych do jego uzasadnienia wpisz w sourceIds.
        Gdy żadna rozmowa nie daje podstaw do odpowiedzi, zwróć quote i answer jako "" oraz sourceIds jako [].
        """;
    var context = JsonSerializer.Serialize(new
    {
        calls = candidates.Select(call => new { call.CallId, call.CallDate, call.ClientName, call.Transcript }),
        question
    }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    using var response = await ollama.PostAsJsonAsync("/api/chat", new
    {
        model = answerModel,
        stream = false,
        think = false,
        options = new { temperature = 0 },
        messages = new[]
        {
            new { role = "system", content = instructions },
            new { role = "user", content = context }
        },
        format = new
        {
            type = "object",
            properties = new
            {
                quote = new { type = "string" },
                answer = new { type = "string" },
                sourceIds = new
                {
                    type = "array",
                    items = new Dictionary<string, object>
                    {
                        ["type"] = "string",
                        ["enum"] = candidates.Select(call => call.CallId).ToArray()
                    }
                }
            },
            required = new[] { "quote", "answer", "sourceIds" }
        }
    });
    if (!response.IsSuccessStatusCode)
        throw new HttpRequestException(await response.Content.ReadAsStringAsync());

    var chat = await response.Content.ReadFromJsonAsync<ChatResponse>();
    var content = chat?.Message?.Content
        ?? throw new InvalidDataException("Ollama zwróciła pustą odpowiedź.");
    var answer = JsonSerializer.Deserialize<GroundedAnswer>(content, JsonSerializerOptions.Web);

    if (answer is null || string.IsNullOrWhiteSpace(answer.Answer) ||
        string.IsNullOrWhiteSpace(answer.Quote) ||
        answer.SourceIds is not { Length: > 0 } ||
        answer.SourceIds.Any(id => !candidates.Any(call => call.CallId == id)) ||
        !candidates.Any(call => answer.SourceIds.Contains(call.CallId) &&
            call.Transcript.Contains(answer.Quote.Trim(), StringComparison.Ordinal)))
    {
        return null;
    }

    var sources = candidates.Where(call => answer.SourceIds.Contains(call.CallId)).ToArray();
    return await SupportsAnswerAsync(ollama, question, answer, sources) ? answer : null;
}

static async Task<bool> SupportsAnswerAsync(
    HttpClient ollama, string question, GroundedAnswer answer, CallFragment[] sources)
{
    const string instructions = """
        Oceń odpowiedź answer względem pytania question i materiału w sources.
        Zwróć supported: true tylko wtedy, gdy odpowiedź dotyczy pytania, każde jej
        twierdzenie wynika ze źródeł, a quote bezpośrednio wspiera co najmniej jedno twierdzenie.
        Odpowiedź częściowa jest dopuszczalna, jeśli jasno wskazuje brakujące informacje.
        Brak informacji w źródłach nie stanowi dowodu żadnego twierdzenia o stanie faktycznym.
        Zwróć obiekt JSON zawierający logiczne pole supported.
        """;
    var content = JsonSerializer.Serialize(new
    {
        sources = sources.Select(call => new { call.CallId, call.ClientName, call.Transcript }),
        answer.Quote,
        answer.Answer,
        question
    },
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    using var response = await ollama.PostAsJsonAsync("/api/chat", new
    {
        model = answerModel,
        stream = false,
        think = false,
        options = new { temperature = 0 },
        messages = new[]
        {
            new { role = "system", content = instructions },
            new { role = "user", content }
        },
        format = new
        {
            type = "object",
            properties = new { supported = new { type = "boolean" } },
            required = new[] { "supported" }
        }
    });
    if (!response.IsSuccessStatusCode)
        throw new HttpRequestException(await response.Content.ReadAsStringAsync());

    var chat = await response.Content.ReadFromJsonAsync<ChatResponse>();
    var verification = chat?.Message?.Content
        ?? throw new InvalidDataException("Ollama zwróciła pustą ocenę odpowiedzi.");
    return JsonSerializer.Deserialize<AnswerVerification>(verification, JsonSerializerOptions.Web)
        is { Supported: true };
}

static float DotProduct(float[] left, float[] right)
{
    var sum = 0f;
    for (var index = 0; index < left.Length; index++)
        sum += left[index] * right[index];

    return sum;
}

record CallFragment(string CallId, DateOnly CallDate, string ClientName, string Text, string Transcript);
record EmbeddingResponse(float[][] Embeddings);
record ChatResponse(ChatMessage? Message);
record ChatMessage(string Content);
record GroundedAnswer(string Quote, string Answer, string[] SourceIds);
record AnswerVerification(bool Supported);
