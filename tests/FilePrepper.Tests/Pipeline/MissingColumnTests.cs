using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.WindowOps;

namespace FilePrepper.Tests.Pipeline;

/// <summary>A mistyped column was passed over, or gave an empty one, and the table looked done.</summary>
public class MissingColumnTests
{
    public static TheoryData<string> Steps => [.. Change.Keys];

    private static readonly Dictionary<string, Func<DataPipeline, DataPipeline>> Change = new()
    {
        ["remove"] = table => table.RemoveColumns("x", "nope"),
        ["rename"] = table => table.RenameColumn("nope", "y"),
        ["normalize"] = table => table.Normalize(["x", "nope"], NormalizationMethod.MinMax),
        ["fill"] = table => table.FillMissing(["x", "nope"], FillMethod.Constant, "0"),
        ["date"] = table => table.ParseDateTime("nope", "yyyy"),
        ["korean"] = table => table.ParseKoreanTime("nope", "y"),
        ["excel"] = table => table.ParseExcelDate("nope"),
        ["extract"] = table => table.ExtractDateFeatures("nope", DateFeatures.Year),
        ["rolling"] = table => table.Rolling(2, AggregationMethod.Sum, ["x", "nope"]),
        ["resample"] = table => table.Resample("t", "1D", AggregationMethod.Sum, ["x", "nope"]),
        ["resample time"] = table => table.Resample("nope", "1D", AggregationMethod.Sum, ["x"]),
    };

    [Theory]
    [MemberData(nameof(Steps))]
    public void Is_refused_and_nothing_is_changed(string step)
    {
        var table = DataPipeline.FromData([new Dictionary<string, string> { ["t"] = "2024-01-01", ["x"] = "" }]);

        var refusal = Assert.Throws<ArgumentException>(() => Change[step](table));

        Assert.Contains("'nope'", refusal.Message);
        Assert.Equal(["t", "x"], table.ColumnNames);
        Assert.Equal([""], table.GetColumn("x"));
    }

    [Theory]
    [MemberData(nameof(Steps))]
    public void A_table_of_no_rows_cannot_say_which_columns_it_lacks(string step) =>
        Assert.Equal(0, Change[step](DataPipeline.FromData(new List<Dictionary<string, string>>())).RowCount);
}
