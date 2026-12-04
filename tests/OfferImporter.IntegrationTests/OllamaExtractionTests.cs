using JuniorQuest.OfferImporter.Adapters.Ollama;
using JuniorQuest.OfferImporter.Adapters.Web;
using JuniorQuest.OfferIngestion;
using Xunit;

namespace OfferImporter.IntegrationTests;

public sealed class OllamaExtractionTests
{
    [LocalOllamaTheory]
    [InlineData("visa.html", "https://visa.wd5.myworkdayjobs.com/en-US/Visa/details/Software-Engineer-Intern_REF089675W-2?locations=6a6b666e8c601001fe3feedf1d4c0000",
        "Software Engineer Intern", "Visa")]
    [InlineData("gs-role.html", "https://higher.gs.com/roles/170636", "Summer Analyst", "Goldman Sachs")]
    public async Task ExtractAsync_ExtractsIndividualOffer(string fixture, string url, string title, string company)
    {
        var offer = await ExtractFixtureAsync(fixture, url);

        Assert.NotNull(offer);
        Assert.Equal(title, offer.Title);
        Assert.Equal(company, offer.Company);
        Assert.Equal(url, offer.PostingUrl);
        Assert.False(string.IsNullOrWhiteSpace(offer.Description));
    }

    [LocalOllamaTheory]
    [InlineData("gs-programme.html", "https://www.goldmansachs.com/careers/students/programs-and-internships/emea/summer-analyst-programme")]
    public async Task ExtractAsync_RejectsGeneralProgramme(string fixture, string url)
    {
        Assert.Null(await ExtractFixtureAsync(fixture, url));
    }

    private static async Task<JobOffer?> ExtractFixtureAsync(string fixture, string url)
    {
        string html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var page = WebPageReader.ParseHtml(url, html);
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var extractor = new OllamaOfferExtractor(new OllamaClient(http));
        var options = new OfferDiscoveryOptions { Industries = [], SeniorityLevels = [] };

        return await extractor.ExtractAsync(page, options);
    }
}

internal sealed class LocalOllamaTheoryAttribute : TheoryAttribute
{
    public LocalOllamaTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("JUNIORQUEST_TEST_OLLAMA") != "1")
            Skip = "Set JUNIORQUEST_TEST_OLLAMA=1 to run against local Ollama.";
    }
}
