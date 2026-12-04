using JuniorQuest.Database;
using JuniorQuest.OfferImporter.Adapters.Ollama;
using JuniorQuest.OfferImporter.Adapters.Web;
using JuniorQuest.OfferIngestion;

const string usage = "Usage: OfferImporter [--url <posting-url>]";
string csvPath = Path.GetFullPath("offers.csv");

if (args.Length == 1 && args[0] is "-h" or "--help")
{
    Console.WriteLine(usage);
    Console.WriteLine($"Run without arguments to find and save offers to {csvPath}.");
    Console.WriteLine("Use --url to extract and save one public job posting without Brave Search.");
    return 0;
}

string? postingUrl = null;
if (args is ["--url", var address] &&
    Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
{
    postingUrl = uri.AbsoluteUri;
}
else if (args.Length > 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

try
{
    using var modelHttp = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    using var reader = new WebPageReader();
    var ollama = new OllamaClient(modelHttp);
    var extractor = new OllamaOfferExtractor(ollama);
    var store = new CsvOfferStore(csvPath);
    var options = new OfferDiscoveryOptions();

    if (postingUrl is not null)
    {
        var ingestion = new OfferIngestionService(extractor, store,
            options with { Industries = [], SeniorityLevels = [] });
        var page = await reader.ReadAsync(postingUrl);
        var (offer, rejectionReason) = await ingestion.ImportPageAsync(page);
        if (offer is null)
        {
            Console.Error.WriteLine(rejectionReason);
            return 1;
        }

        Console.WriteLine($"Saved {offer.Title} at {offer.Company} to {csvPath}.");
        return 0;
    }

    var saved = await ImportOffersAsync(new OfferIngestionService(extractor, store, options),
        reader, ollama);
    Console.WriteLine($"Saved {saved.Count} offer(s) to {csvPath}.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Offer ingestion failed: {exception.Message}");
    return 1;
}

static async Task<IReadOnlyList<JobOffer>> ImportOffersAsync(
    OfferIngestionService ingestion, WebPageReader reader, OllamaClient ollama)
{
    string braveKey = Environment.GetEnvironmentVariable("BRAVE_SEARCH_API_KEY")
        ?? throw new InvalidOperationException("Set BRAVE_SEARCH_API_KEY before ingesting offers.");

    using var searchHttp = new HttpClient();
    var search = new BraveWebSearch(searchHttp, braveKey);
    var model = new OllamaOfferDiscoveryModel(ollama);
    var finder = new OfferFinder(model, search, reader);

    return await ingestion.RunAsync(finder);
}
