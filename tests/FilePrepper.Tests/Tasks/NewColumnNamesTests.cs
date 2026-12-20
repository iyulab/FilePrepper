using FilePrepper.Tasks;
using FilePrepper.Pipeline;
using FilePrepper.Tasks.BasicStatistics;
using FilePrepper.Tasks.CreateLagFeatures;
using FilePrepper.Tasks.OneHotEncoding;
using FilePrepper.Tasks.Unpivot;
using FilePrepper.Tasks.WindowOps;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>A new column of the name another one has was written over it, and the command succeeded.</summary>
public sealed class NewColumnNamesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-names-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private async Task AssertRefused(string table, string name, Func<string, string, Task<bool>> run)
    {
        var (input, output) = (Path.Combine(_dir, "in.csv"), Path.Combine(_dir, "out.csv"));
        File.WriteAllText(input, table);

        var refusal = await Assert.ThrowsAsync<ValidationException>(() => run(input, output));

        Assert.Contains($"'{name}'", refusal.Message);
        Assert.False(File.Exists(output));
    }

    [Theory]
    [InlineData("a,a_x\nx,kept\n", "a_x")] // the input has a_x
    [InlineData("a,a_b\nb_c,c\n", "a_b_c")] // both columns make it
    public Task A_category(string table, string name) => AssertRefused(table, name, (input, output) =>
        new OneHotEncodingTask(NullLogger<OneHotEncodingTask>.Instance).ExecuteAsync(new TaskContext(new OneHotEncodingOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = table.StartsWith("a,a_b") ? ["a", "a_b"] : ["a"],
        })));

    [Fact]
    public Task A_statistic() => AssertRefused("x,x_stat_Mean\n1,kept\n", "x_stat_Mean", (input, output) =>
        new BasicStatisticsTask(NullLogger<BasicStatisticsTask>.Instance).ExecuteAsync(new TaskContext(new BasicStatisticsOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["x"],
            Statistics = [StatisticType.Mean],
        })));

    [Fact]
    public Task A_rolling_window() => AssertRefused("x,x_rolling\n1,kept\n", "x_rolling", (input, output) =>
        new WindowTask(NullLogger<WindowTask>.Instance).ExecuteAsync(new TaskContext(new WindowOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["x"],
            Type = WindowType.Rolling,
        })));

    [Theory]
    [InlineData("v_lag1", "v_lag1")] // kept, and made
    [InlineData("nosuch", "nosuch")] // was left out without a word
    public Task A_lag_and_a_column_to_keep(string keep, string name) => AssertRefused("g,t,v,v_lag1\na,1,2,kept\na,2,3,kept\n", name, (input, output) =>
        new CreateLagFeaturesTask(NullLogger<CreateLagFeaturesTask>.Instance).ExecuteAsync(new TaskContext(new CreateLagFeaturesOption
        {
            InputPath = input,
            OutputPath = output,
            GroupByColumns = ["g"],
            TimeColumn = "t",
            LagColumns = ["v"],
            LagPeriods = [1],
            KeepColumns = [keep],
        })));

    [Theory]
    [InlineData("id", "row", "id")]
    [InlineData("v", "id", "id")]
    [InlineData("v", "v", "v")]
    public async Task An_unpivoted_column(string value, string index, string name)
    {
        await AssertRefused("id,a,b\n1,2,3\n", name, (input, output) =>
            new UnpivotTask(NullLogger<UnpivotTask>.Instance).ExecuteAsync(new TaskContext(new UnpivotOption
            {
                InputPath = input,
                OutputPath = output,
                BaseColumns = ["id"],
                ColumnGroups = [new() { Columns = ["a"] }, new() { Columns = ["b"] }],
                IndexColumnName = index,
                ValueColumnNames = [value],
            })));

        var wide = DataPipeline.FromData([new Dictionary<string, string> { ["id"] = "1", ["a"] = "2" }]);
        Assert.Throws<ArgumentException>(() => wide.Unpivot(["id"], [new UnpivotColumnGroup { Columns = ["a"] }], index, [value]));
    }
}
