using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.WindowOps;

namespace FilePrepper.Tests.Pipeline;

/// <summary>The columns were read off the first row, so one it had no value for was gone from the table.</summary>
public class ColumnsAreKeptTests
{
    /// <summary>A table written as its header and rows: <c>Table("a,b", "1,2")</c>.</summary>
    private static DataPipeline Table(string header, params string[] rows) => DataPipeline.FromData(
        rows.Select(row => header.Split(',').Zip(row.Split(',')).ToDictionary(cell => cell.First, cell => cell.Second)).ToList());

    [Fact]
    public void A_column_only_a_later_row_has()
    {
        var table = DataPipeline.FromData([new Dictionary<string, string> { ["a"] = "1" }, new Dictionary<string, string> { ["b"] = "3", ["a"] = "2" }]);

        Assert.Equal(["a", "b"], table.ColumnNames);
        Assert.Equal(["", "3"], table.GetColumn("b"));
    }

    [Fact]
    public void The_parts_of_a_date_when_the_first_date_is_not_one()
    {
        var table = Table("d,x", "unknown,1", "2024-02-03,2").ExtractDateFeatures("d", DateFeatures.Year).Normalize("x", NormalizationMethod.MinMax);

        Assert.Equal(["d", "x", "d_Year", "x_normalized"], table.ColumnNames);
        Assert.Equal(["", "2024"], table.GetColumn("d_Year"));
    }

    [Fact]
    public void An_aggregate_of_no_groups()
    {
        var table = Table("k,x", ",1").GroupBy("k").Aggregate([("x", AggregationMethod.Sum)]);

        Assert.Equal(["k", "x_sum"], table.ColumnNames);
        Assert.Equal(0, table.RowCount);
    }
}
