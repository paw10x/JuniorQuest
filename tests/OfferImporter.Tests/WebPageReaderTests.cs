using JuniorQuest.OfferImporter.Adapters.Web;
using Xunit;

namespace OfferImporter.Tests;

public sealed class WebPageReaderTests
{
    [Fact]
    public void ParseHtml_PreservesWorkdayJobPostingFromJsonLd()
    {
        const string url = "https://visa.wd5.myworkdayjobs.com/en-US/Visa/details/Software-Engineer-Intern_REF089675W-2?locations=6a6b666e8c601001fe3feedf1d4c0000";
        string html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "visa.html"));

        var page = WebPageReader.ParseHtml(url, html);

        Assert.Equal(url, page.Url);
        Assert.StartsWith("Structured job posting (Schema.org JobPosting):", page.Text);
        Assert.Contains("Software Engineer Intern", page.Text);
        Assert.Contains("Visa operates a global payments network", page.Text);
        Assert.DoesNotContain("<script", page.Text);
    }
}
