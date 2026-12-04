using System.Text;
using AwesomeAssertions;
using FilePrepper.Pipeline;
using FilePrepper.Utils;
using Parquet.Serialization;

namespace FilePrepper.Tests.Pipeline;

/// <summary>
/// A syllable written whole (NFC) and the same syllable written as its letters (NFD) are the same text. Every reader puts the text it
/// reads in NFC, so a table gives the same cells whichever format holds it — the delimited-text readers did, and the workbook, Parquet,
/// JSON and XML readers handed the letters on, so a table converted from one of them did not match a model trained on the same table.
/// </summary>
public class SameTextInEveryFormatTests : IDisposable
{
    private static readonly string City = "서울";
    private static readonly string CityAsLetters = City.Normalize(NormalizationForm.FormD);
    private static readonly string Column = "도시";
    private static readonly string ColumnAsLetters = Column.Normalize(NormalizationForm.FormD);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"fp-same-text-{Guid.NewGuid():N}");

    public SameTextInEveryFormatTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }

    public sealed class Row
    {
        public string Place { get; set; } = "";
    }

    [Fact]
    public void The_fixture_is_written_as_letters()
    {
        string.Equals(City, CityAsLetters, StringComparison.Ordinal).Should().BeFalse();
        string.Equals(Column, ColumnAsLetters, StringComparison.Ordinal).Should().BeFalse();
    }

    [Fact]
    public async Task A_workbook_written_as_letters_reads_as_syllables()
    {
        var path = Path.Combine(_dir, "t.xlsx");
        await ExcelUtils.WriteExcelFileAsync(path, [new() { [ColumnAsLetters] = CityAsLetters }], [ColumnAsLetters]);

        await AssertSyllables(await ExcelUtils.ReadExcelFileAsync(path), Column);
        await AssertSyllables(await DataPipeline.FromFileAsync(path), Column);
    }

    [Fact]
    public async Task Json_written_as_letters_reads_as_syllables()
    {
        var path = Path.Combine(_dir, "t.json");
        await File.WriteAllTextAsync(path, $"[{{\"{ColumnAsLetters}\":\"{CityAsLetters}\"}}]", new UTF8Encoding(false));

        await AssertSyllables(await JsonUtils.ReadJsonFileAsync(path), Column);
        await AssertSyllables(await DataPipeline.FromFileAsync(path), Column);
    }

    [Fact]
    public async Task Parquet_written_as_letters_reads_as_syllables()
    {
        var path = Path.Combine(_dir, "t.parquet");
        await ParquetSerializer.SerializeAsync(new[] { new Row { Place = CityAsLetters } }, path);

        await AssertSyllables(await ParquetUtils.ReadParquetFileAsync(path), nameof(Row.Place));
        await AssertSyllables(await DataPipeline.FromFileAsync(path), nameof(Row.Place));
    }

    [Fact]
    public async Task Xml_written_as_letters_reads_as_syllables()
    {
        var path = Path.Combine(_dir, "t.xml");
        await File.WriteAllTextAsync(path, $"<rows><row><{ColumnAsLetters}>{CityAsLetters}</{ColumnAsLetters}></row></rows>", new UTF8Encoding(false));

        await AssertSyllables(await DataPipeline.FromXmlAsync(path), Column);
    }

    private static Task AssertSyllables((List<Dictionary<string, string>> records, List<string> headers) table, string column)
    {
        table.headers.Should().Equal([column]);
        table.records.Should().ContainSingle();
        string.Equals(table.records[0][column], City, StringComparison.Ordinal).Should().BeTrue();
        return Task.CompletedTask;
    }

    private static async Task AssertSyllables(DataPipeline pipeline, string column)
    {
        var csv = Path.GetTempFileName();
        try
        {
            await pipeline.ToCsvAsync(csv);
            var text = await File.ReadAllTextAsync(csv);
            text.Contains(column, StringComparison.Ordinal).Should().BeTrue();
            text.Contains(City, StringComparison.Ordinal).Should().BeTrue();
            text.IsNormalized(NormalizationForm.FormC).Should().BeTrue();
        }
        finally
        {
            File.Delete(csv);
        }
    }
}
