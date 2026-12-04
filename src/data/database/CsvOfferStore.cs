using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JuniorQuest.OfferIngestion;
using Microsoft.VisualBasic.FileIO;

namespace JuniorQuest.Database;

public sealed class CsvOfferStore : IOfferStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly SemaphoreSlim WriteLock = new(1, 1);
    private readonly string path;

    public CsvOfferStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = Path.GetFullPath(path);
    }

    public async Task UpsertAsync(JobOffer offer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentException.ThrowIfNullOrWhiteSpace(offer.Id);

        JsonProperty[] fields = JsonSerializer.SerializeToElement(offer, Json).EnumerateObject().ToArray();
        string[] header = fields.Select(field => field.Name).ToArray();
        string[] row = fields.Select(field => FormatCell(field.Value)).ToArray();
        int idColumn = Array.IndexOf(header, "id");
        int discoveredAtColumn = Array.IndexOf(header, "discoveredAt");

        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            var rows = new List<string[]> { header };
            if (File.Exists(path))
            {
                using var parser = new TextFieldParser(path, Encoding.UTF8)
                {
                    HasFieldsEnclosedInQuotes = true,
                    TrimWhiteSpace = false
                };
                parser.SetDelimiters(",");

                if (!parser.EndOfData && !header.SequenceEqual(parser.ReadFields()!))
                    throw new InvalidDataException("The CSV header does not match the job offer model.");

                while (!parser.EndOfData)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string[] existing = parser.ReadFields()!;
                    if (existing.Length != header.Length)
                        throw new InvalidDataException("A CSV row has the wrong number of columns.");

                    rows.Add(existing);
                }
            }

            int index = rows.FindIndex(1, existing => existing[idColumn] == offer.Id);
            if (index >= 0)
            {
                row[discoveredAtColumn] = rows[index][discoveredAtColumn];
                rows[index] = row;
            }
            else
            {
                rows.Add(row);
            }

            await WriteAsync(rows, cancellationToken);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    private async Task WriteAsync(List<string[]> rows, CancellationToken cancellationToken)
    {
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (stream)
            await using (var writer = new StreamWriter(stream) { NewLine = "\r\n" })
            {
                foreach (string[] row in rows)
                {
                    string line = string.Join(",", row.Select(cell => "\"" + cell.Replace("\"", "\"\"") + "\""));
                    await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static string FormatCell(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "",
        JsonValueKind.String => value.GetString()!,
        _ => value.GetRawText()
    };
}
