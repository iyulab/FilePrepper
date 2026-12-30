using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.WindowOps;

namespace FilePrepper.Tests.Pipeline;

/// <summary>A new column of the name another one has was written over it, or the table had two columns of one name, which cannot be read back.</summary>
public sealed class PipelineColumnNamesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-pipe-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>A table written as its header and rows: <c>Table("a,b", "1,2")</c>.</summary>
    private static DataPipeline Table(string header, params string[] rows) => DataPipeline.FromData(
        rows.Select(row => header.Split(',').Zip(row.Split(',')).ToDictionary(cell => cell.First, cell => cell.Second)).ToList());

    private static void AssertRefused(string name, DataPipeline table, Func<DataPipeline, DataPipeline> change)
    {
        var columns = table.ColumnNames.ToList();
        var cells = columns.Select(column => table.GetColumn(column).ToList()).ToList();

        var refusal = Assert.Throws<ArgumentException>(() => change(table));

        Assert.Contains($"'{name}'", refusal.Message);
        Assert.Equal(columns, table.ColumnNames);
        Assert.Equal(cells, columns.Select(column => table.GetColumn(column).ToList()));
    }

    [Fact]
    public void Renaming() => AssertRefused("b", Table("a,b", "1,2"), table => table.RenameColumn("a", "b"));

    [Fact]
    public void Renaming_a_column_to_its_own_name_changes_nothing() =>
        Assert.Equal(["1"], Table("a", "1").RenameColumn("a", "a").GetColumn("a"));

    [Theory]
    [InlineData("_rolling", "x_rolling")]
    [InlineData("", "x")] // each window then read the results of the ones before
    public void A_rolling_window(string suffix, string name) =>
        AssertRefused(name, Table("x,x_rolling", "1,kept"), table => table.Rolling(2, AggregationMethod.Sum, ["x"], suffix));

    [Fact]
    public void A_normalized_column() =>
        AssertRefused("x_normalized", Table("x,x_normalized", "1,kept", "2,kept"), table => table.Normalize("x", NormalizationMethod.MinMax));

    [Fact]
    public void A_normalized_column_goes_where_it_is_told()
    {
        var table = Table("x,y", "1,old", "2,old").Normalize("x", NormalizationMethod.MinMax, "y");

        Assert.Equal(["x", "y"], table.ColumnNames);
        Assert.Equal(["0", "1"], table.GetColumn("y"));
    }

    [Fact]
    public void A_part_of_a_date() =>
        AssertRefused("d_Year", Table("d,d_Year", "2024-02-03,kept"), table => table.ExtractDateFeatures("d", DateFeatures.Year | DateFeatures.Month));

    [Fact]
    public void Two_aggregates_of_a_column_under_one_suffix() => AssertRefused("x_agg", Table("k,x", "a,1", "a,3"),
        table => table.GroupBy("k").Aggregate([("x", AggregationMethod.Sum), ("x", AggregationMethod.Mean)], suffixFormat: "_agg"));

    [Fact]
    public void An_aggregate_and_the_key() =>
        AssertRefused("k", Table("k", "a"), table => table.GroupBy("k").Aggregate([("k", AggregationMethod.Count)], suffixFormat: ""));

    [Fact]
    public void The_time_of_a_window() =>
        AssertRefused("t", Table("t,x", "2024-01-01,1"), table => table.Resample("t", "1D", AggregationMethod.Count, ["x", "t"]));

    [Fact]
    public void A_column_named_twice_is_made_once()
    {
        var table = Table("t,x", "2024-01-01,1");

        Assert.Equal(["t", "x"], table.Resample("t", "1D", AggregationMethod.Sum, ["x", "x"]).ColumnNames);
        Assert.Equal(["t", "x", "x_rolling"], table.Rolling(2, AggregationMethod.Sum, ["x", "x"]).ColumnNames);
    }

    [Fact]
    public async Task The_source_of_files_that_have_such_a_column()
    {
        File.WriteAllText(Path.Combine(_dir, "1.csv"), "SourceFile,x\na,1\n");
        File.WriteAllText(Path.Combine(_dir, "2.csv"), "SourceFile,x\nb,2\n");

        // Files of one header were refused for a mismatch.
        var table = await DataPipeline.ConcatCsvAsync("*.csv", _dir);
        Assert.Equal(["a", "b"], table.GetColumn("SourceFile"));

        // As every method of the pipeline refuses a taken name, not as a file that could not be read.
        var refusal = await Assert.ThrowsAsync<ArgumentException>(() => DataPipeline.ConcatCsvAsync("*.csv", _dir, addSourceColumn: true));
        Assert.Contains("'SourceFile'", refusal.Message);
        refusal = await Assert.ThrowsAsync<ArgumentException>(() => DataPipeline.ConcatCsvAsync("*.csv", _dir, true, new FilenameMetadataOptions()));
        Assert.Contains("'SourceFile'", refusal.Message);
    }
}
