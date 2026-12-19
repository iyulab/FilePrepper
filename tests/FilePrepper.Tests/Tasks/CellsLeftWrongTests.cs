using FilePrepper.Tasks;
using FilePrepper.Tasks.NormalizeData;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>Commands that reported success over cells they had left, or made, wrong.</summary>
public sealed class CellsLeftWrongTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-cells-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string Out => Path.Combine(_dir, "out.csv");

    private string Input(params string[] lines)
    {
        var path = Path.Combine(_dir, "in.csv");
        File.WriteAllLines(path, lines);
        return path;
    }

    private Task<bool> Normalize(string input, NormalizationMethod method, params string[] columns) =>
        new NormalizeDataTask(NullLogger<NormalizeDataTask>.Instance).ExecuteAsync(new TaskContext(new NormalizeDataOption
        {
            InputPath = input,
            OutputPath = Out,
            TargetColumns = columns,
            Method = method,
        }));

    [Fact]
    public async Task Normalize_does_not_leave_a_number_raw_because_another_column_of_its_row_is_empty()
    {
        // b was 0, 200, 1: the row with an empty "a" was passed over whole, and its b was in no statistic either.
        Assert.True(await Normalize(Input("a,b", "10,100", ",200", "30,500"), NormalizationMethod.MinMax, "a", "b"));

        Assert.Equal(["a,b", "0,0", ",0.25", "1,1"], File.ReadAllLines(Out));
    }

    [Fact]
    public async Task Normalize_leaves_a_column_without_a_number_as_it_is()
    {
        Assert.True(await Normalize(Input("a,b", "x,100", "y,200"), NormalizationMethod.MinMax, "a", "b"));

        Assert.Equal(["a,b", "x,0", "y,1"], File.ReadAllLines(Out));
    }

    [Fact]
    public async Task Robust_takes_the_median_and_the_interquartile_range()
    {
        // It gave z-scores. Median 3, quartiles 2 and 4.
        Assert.True(await Normalize(Input("a,k", "1,x", "2,x", "3,x", "4,x", "103,x"), NormalizationMethod.Robust, "a"));

        Assert.Equal(["a,k", "-1,x", "-0.5,x", "0,x", "0.5,x", "50,x"], File.ReadAllLines(Out));
    }

    [Fact]
    public async Task Robust_refuses_a_column_whose_quartiles_are_one_value()
    {
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Normalize(Input("a,k", "1,x", "1,x", "1,x", "1,x", "9,x"), NormalizationMethod.Robust, "a"));

        Assert.Contains("'a'", refusal.Message);
        Assert.False(File.Exists(Out));
    }
}
