using FilePrepper.Pipeline;
using FilePrepper.Tasks;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.ScaleData;
using FilePrepper.Tasks.WindowOps;
using FilePrepper.Utils;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// A column of one value has no spread: its deviation is zero and so is each distance from its mean. The mean of ten times 0.1 is not 0.1 as a
/// double, so a deviation summed from distances is a rounding error to divide by; and a column of small numbers has a small spread, not none.
/// </summary>
public sealed class OneValueColumnTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-one-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static readonly string[] TenTimesATenth = [.. Enumerable.Repeat("0.1", 10)];
    private static readonly string[] Small = ["1E-14", "2E-14", "3E-14"];

    private static double[] Numbers(IEnumerable<string> cells) => [.. cells.Select(NumberText.Parse)];

    private string Input(string[] cells)
    {
        var path = Path.Combine(_dir, "in.csv");
        File.WriteAllLines(path, ["a,k", .. cells.Select(c => $"{c},x")]);
        return path;
    }

    private double[] Result() => Numbers(File.ReadAllLines(Path.Combine(_dir, "out.csv")).Skip(1).Select(l => l.Split(',')[0]));

    private async Task<double[]> Normalize(NormalizationMethod method, string[] cells)
    {
        Assert.True(await new NormalizeDataTask(NullLogger<NormalizeDataTask>.Instance).ExecuteAsync(new TaskContext(new NormalizeDataOption
        {
            InputPath = Input(cells),
            OutputPath = Path.Combine(_dir, "out.csv"),
            TargetColumns = ["a"],
            Method = method,
        })));
        return Result();
    }

    private async Task<double[]> Scale(ScaleMethod method, string[] cells)
    {
        Assert.True(await new ScaleDataTask(NullLogger<ScaleDataTask>.Instance).ExecuteAsync(new TaskContext(new ScaleDataOption
        {
            InputPath = Input(cells),
            OutputPath = Path.Combine(_dir, "out.csv"),
            TargetColumns = ["a"],
            ScaleColumns = [new ScaleColumnOption { ColumnName = "a", Method = method }],
        })));
        return Result();
    }

    private static DataPipeline Table(string[] cells) => DataPipeline.FromData(cells.Select(c => new Dictionary<string, string> { ["a"] = c }));

    private static double[] Column(DataPipeline table, string name) => Numbers(table.ToDataFrame().GetColumn(name));

    [Fact]
    public async Task The_z_score_of_one_value_is_zero_on_every_path()
    {
        Assert.All(await Normalize(NormalizationMethod.ZScore, TenTimesATenth), z => Assert.Equal(0, z));
        Assert.All(await Scale(ScaleMethod.Standardization, TenTimesATenth), z => Assert.Equal(0, z));
        Assert.All(Column(Table(TenTimesATenth).Normalize(["a"], NormalizationMethod.ZScore), "a"), z => Assert.Equal(0, z));
        Assert.All(Column(Table(TenTimesATenth).Normalize("a", NormalizationMethod.ZScore), "a_normalized"), z => Assert.Equal(0, z));
    }

    [Fact]
    public void The_deviation_of_one_value_is_zero()
    {
        Assert.Equal(0, MathUtils.CalculateStandardDeviation(Numbers(TenTimesATenth)));
        Assert.Equal(0, Table(TenTimesATenth).GetStatistics("a").Std);
        Assert.Equal(0, MathUtils.CalculateZScore(0.1, MathUtils.CalculateMean(Numbers(TenTimesATenth)), MathUtils.CalculateStandardDeviation(Numbers(TenTimesATenth))));
    }

    [Fact]
    public async Task Small_numbers_that_differ_keep_their_differences()
    {
        double[] z = [-Math.Sqrt(1.5), 0, Math.Sqrt(1.5)];
        double[] unit = [0, 0.5, 1];

        Near(z, await Normalize(NormalizationMethod.ZScore, Small));
        Near(unit, await Normalize(NormalizationMethod.MinMax, Small));
        Near(z, Column(Table(Small).Normalize(["a"], NormalizationMethod.ZScore), "a"));
        Near(unit, Column(Table(Small).Normalize(["a"], NormalizationMethod.MinMax), "a"));
    }

    private static void Near(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], actual[i], 1e-9);
    }
}
