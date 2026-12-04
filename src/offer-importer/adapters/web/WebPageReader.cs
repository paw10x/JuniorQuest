using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using JuniorQuest.OfferIngestion.Tools;

namespace JuniorQuest.OfferImporter.Adapters.Web;

/// <summary>Reads bounded public HTML pages. JavaScript is not executed.</summary>
internal sealed class WebPageReader : IWebPageReader, IDisposable
{
    private readonly HttpClient http;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    public WebPageReader()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = async (context, token) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);

                if (addresses.Length == 0 || addresses.Any(address => !IsPublic(address)))
                    throw new HttpRequestException("Page address must be public.");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);

                try
                {
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, token);

                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            }
        };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("JuniorQuest/1.0");
    }

    public async Task<WebPage> ReadAsync(string url, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        try
        {
            var uri = new Uri(url, UriKind.Absolute);

            for (int redirects = 0; redirects <= 5; redirects++)
            {
                if (uri.Scheme is not ("http" or "https") || uri.IsLoopback || uri.UserInfo.Length != 0 ||
                    IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && !IsPublic(ip))
                    throw new HttpRequestException("Page URL must be public HTTP(S).");
                using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    var target = response.Headers.Location ?? throw new HttpRequestException("Missing redirect target.");
                    uri = new Uri(uri, target);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                var mediaType = response.Content.Headers.ContentType?.MediaType;

                if (mediaType is not ("text/html" or "application/xhtml+xml" or "text/plain"))
                    throw new HttpRequestException("Unsupported page content type.");
                await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, timeout.Token);
                var html = await response.Content.ReadAsStringAsync(timeout.Token);

                if (mediaType == "text/plain") return new WebPage(uri.AbsoluteUri, html, []);

                return ParseHtml(uri.AbsoluteUri, html);
            }

            throw new HttpRequestException("Too many page redirects.");
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        { throw new HttpRequestException("Page read timed out.", ex); }
        catch (RegexMatchTimeoutException ex)
        { throw new HttpRequestException("Page parsing timed out.", ex); }
    }

    internal static WebPage ParseHtml(string url, string html)
    {
        var baseUri = new Uri(url);
        var structuredPostings = ReadStructuredPostings(html);
        // Lightweight extraction for server-rendered pages; not a browser DOM parser.
        html = Regex.Replace(html, @"<(script|style|noscript)\b[^>]*>.*?</\1\s*>", " ",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout);
        var links = new List<WebPageLink>();

        foreach (Match match in Regex.Matches(html,
            "<a\\b[^>]*href\\s*=\\s*[\"']([^\"']+)[\"'][^>]*>(.*?)</a\\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout))
        {
            if (Uri.TryCreate(baseUri, WebUtility.HtmlDecode(match.Groups[1].Value), out var link) &&
                link.Scheme is "http" or "https")
                links.Add(new WebPageLink(Text(match.Groups[2].Value), link.AbsoluteUri));

            if (links.Count >= 100) break;
        }

        string text = string.Join("\n\n", structuredPostings.Append(Text(html))).Trim();
        return new WebPage(url, text, links);
    }

    private static IReadOnlyList<string> ReadStructuredPostings(string html)
    {
        var postings = new List<string>();
        foreach (Match script in Regex.Matches(html,
            """<script\b[^>]*\btype\s*=\s*(?:"application/ld\+json"|'application/ld\+json')[^>]*>(.*?)</script\s*>""",
            RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout))
        {
            try
            {
                using var document = JsonDocument.Parse(script.Groups[1].Value);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("@type", out var type) &&
                    type.ValueKind == JsonValueKind.String && type.GetString() == "JobPosting")
                    postings.Add("Structured job posting (Schema.org JobPosting):\n" + root.GetRawText());
            }
            catch (JsonException)
            {
                // Malformed metadata does not prevent extraction from the visible page.
            }
        }

        return postings;
    }

    private static string Text(string html) => Regex.Replace(WebUtility.HtmlDecode(
        Regex.Replace(html, "<[^>]+>", " ", RegexOptions.Singleline, RegexTimeout)),
        @"\s+", " ", RegexOptions.None, RegexTimeout).Trim();

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) return IsPublic(address.MapToIPv4());

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return (bytes[0] & 0xe0) == 0x20 && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8);

        return bytes[0] is not (0 or 10 or 127) && bytes[0] < 224 &&
            !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
            !(bytes[0] == 169 && bytes[1] == 254) &&
            !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
            !(bytes[0] == 192 && bytes[1] == 168) &&
            !(bytes[0] == 192 && bytes[1] == 0) &&
            !(bytes[0] == 198 && bytes[1] is 18 or 19);
    }

    public void Dispose() => http.Dispose();
}
