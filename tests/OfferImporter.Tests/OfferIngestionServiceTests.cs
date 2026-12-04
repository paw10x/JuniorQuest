using System.Globalization;
using JuniorQuest.Database;
using JuniorQuest.OfferImporter.Adapters.Web;
using JuniorQuest.OfferIngestion;
using JuniorQuest.OfferIngestion.Tools;
using Microsoft.VisualBasic.FileIO;
using Xunit;

namespace OfferImporter.Tests;

public sealed class OfferIngestionServiceTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("offer-importer-tests-");
    private string CsvPath => Path.Combine(directory.FullName, "offers.csv");

    [Theory]
    [InlineData("visa.html", "https://visa.wd5.myworkdayjobs.com/en-US/Visa/details/Software-Engineer-Intern_REF089675W-2?locations=6a6b666e8c601001fe3feedf1d4c0000",
        "Software Engineer Intern", "Visa")]
    [InlineData("gs-role.html", "https://higher.gs.com/roles/170636", "Summer Analyst", "Goldman Sachs")]
    public async Task ImportPage_WritesAcceptedOfferToCsv(string fixture, string url, string title, string company)
    {
        var page = ReadPage(fixture, url);
        var service = CreateService(new JobOffer(title, company, "Software development internship."));

        var (offer, rejectionReason) = await service.ImportPageAsync(page);

        Assert.Null(rejectionReason);
        Assert.NotNull(offer);
        Assert.Equal(url, offer.PostingUrl);

        using var parser = new TextFieldParser(CsvPath);
        parser.SetDelimiters(",");
        string[] header = parser.ReadFields()!;
        string[] row = parser.ReadFields()!;
        Assert.Equal(offer.Id, row[Array.IndexOf(header, "id")]);
        Assert.Equal(title, row[Array.IndexOf(header, "title")]);
        Assert.Equal(company, row[Array.IndexOf(header, "company")]);
        Assert.True(parser.EndOfData);
    }

    [Fact]
    public async Task ImportPage_SameUrl_UpdatesOneCsvRowAndPreservesDiscoveryTime()
    {
        const string url = "https://higher.gs.com/roles/170636";
        const string updatedDescription = "Updated description with new responsibilities.";
        var page = ReadPage("gs-role.html", url);
        var initial = new JobOffer("Summer Analyst", "Goldman Sachs", "Original description.");
        var firstTime = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var secondTime = firstTime.AddDays(1);

        var (first, firstRejection) = await CreateService(initial, new FixedClock(firstTime)).ImportPageAsync(page);
        var (second, secondRejection) = await CreateService(
            initial with { Description = updatedDescription }, new FixedClock(secondTime)).ImportPageAsync(page);

        Assert.Null(firstRejection);
        Assert.Null(secondRejection);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(secondTime, second.DiscoveredAt);

        using var parser = new TextFieldParser(CsvPath);
        parser.SetDelimiters(",");
        string[] header = parser.ReadFields()!;
        string[] row = parser.ReadFields()!;
        Assert.Equal(first.Id, row[Array.IndexOf(header, "id")]);
        Assert.Equal(url, row[Array.IndexOf(header, "postingUrl")]);
        Assert.Equal(updatedDescription, row[Array.IndexOf(header, "description")]);
        Assert.Equal(firstTime, DateTimeOffset.Parse(row[Array.IndexOf(header, "discoveredAt")],
            CultureInfo.InvariantCulture));
        Assert.True(parser.EndOfData);
    }

    [Fact]
    public async Task ImportPage_ModelRejectsProgramme_DoesNotCreateCsv()
    {
        var page = ReadPage("gs-programme.html",
            "https://www.goldmansachs.com/careers/students/programs-and-internships/emea/summer-analyst-programme");

        var (offer, rejectionReason) = await CreateService(null).ImportPageAsync(page);

        Assert.Null(offer);
        Assert.Equal("The model did not return a job offer for this page.", rejectionReason);
        Assert.False(File.Exists(CsvPath));
    }

    [Fact]
    public async Task ImportPage_MissingCompany_FailsValidationWithoutCreatingCsv()
    {
        var page = ReadPage("visa.html", "https://visa.wd5.myworkdayjobs.com/en-US/Visa/details/Software-Engineer-Intern_REF089675W-2?locations=6a6b666e8c601001fe3feedf1d4c0000");
        var service = CreateService(new JobOffer("Software Engineer Intern", "", "Software development internship."));

        var (offer, rejectionReason) = await service.ImportPageAsync(page);

        Assert.Null(offer);
        Assert.Equal("The extracted offer failed validation.", rejectionReason);
        Assert.False(File.Exists(CsvPath));
    }

    private OfferIngestionService CreateService(JobOffer? response, TimeProvider? clock = null) => new(
        new StubExtractor(response),
        new CsvOfferStore(CsvPath),
        new OfferDiscoveryOptions { Industries = [], SeniorityLevels = [] },
        clock);

    private static WebPage ReadPage(string fixture, string url) =>
        WebPageReader.ParseHtml(url, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));

    public void Dispose() => directory.Delete(recursive: true);

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubExtractor(JobOffer? response) : IOfferExtractor
    {
        public Task<JobOffer?> ExtractAsync(WebPage page, OfferDiscoveryOptions scope,
            CancellationToken cancellationToken = default) => Task.FromResult(response);
    }
}
