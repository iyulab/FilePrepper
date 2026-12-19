using FilePrepper.Tasks;
using FilePrepper.Tasks.ColumnInteraction;
using FilePrepper.Tasks.FillMissingValues;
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

    private Task<bool> Fill(FillMissingValuesOption options, params string[] lines)
    {
        options.InputPath = Input(lines);
        options.OutputPath = Out;
        return new FillMissingValuesTask(NullLogger<FillMissingValuesTask>.Instance).ExecuteAsync(new TaskContext(options));
    }

    private Task<bool> Custom(string expression, int columns, string input) =>
        new ColumnInteractionTask(NullLogger<ColumnInteractionTask>.Instance).ExecuteAsync(new TaskContext(new ColumnInteractionOption
        {
            InputPath = input,
            OutputPath = Out,
            SourceColumns = [.. Enumerable.Range(1, columns).Select(i => $"c{i}")],
            Operation = OperationType.Custom,
            CustomExpression = expression,
            OutputColumn = "z",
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

    [Fact]
    public async Task Interpolation_starts_from_a_zero_in_the_first_row()
    {
        // The gap was left empty: (row 0, value 0) was taken for "no value before it".
        Assert.True(await Fill(new() { FillMethods = [new() { ColumnName = "a", Method = FillMethod.LinearInterpolation }] },
            "k,a", "1,0", "2,", "3,", "4,3"));

        Assert.Equal(["k,a", "1,0", "2,1", "3,2", "4,3"], File.ReadAllLines(Out));
    }

    [Fact]
    public async Task Filling_into_a_new_column_keeps_the_one_it_came_from()
    {
        Assert.True(await Fill(new()
        {
            FillMethods = [new() { ColumnName = "a", Method = FillMethod.Mean }, new() { ColumnName = "b", Method = FillMethod.ForwardFill }],
            AppendToSource = true,
            OutputColumnTemplate = "{column}_filled",
        }, "a,b", "1,x", ",", "3,y"));

        Assert.Equal(["a,b,a_filled,b_filled", "1,x,1,x", ",,2,x", "3,y,3,y"], File.ReadAllLines(Out));
    }

    [Theory]
    [InlineData("b")] // a column the file has
    [InlineData("filled")] // one name for two columns
    public async Task Filling_into_a_column_that_is_taken_is_refused(string template)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Fill(new()
        {
            FillMethods = [new() { ColumnName = "a", Method = FillMethod.Mean }, new() { ColumnName = "b", Method = FillMethod.Mean }],
            AppendToSource = true,
            OutputColumnTemplate = template,
        }, "a,b", "1,2", ",3"));

        Assert.False(File.Exists(Out));
    }

    [Fact]
    public async Task An_output_column_without_append_to_source_is_refused()
    {
        var refusal = await Assert.ThrowsAsync<ValidationException>(() => Fill(new()
        {
            FillMethods = [new() { ColumnName = "a", Method = FillMethod.Mean }],
            OutputColumnTemplate = "{column}_filled",
        }, "a,b", "1,2", ",3"));

        Assert.Contains("AppendToSource", refusal.Message);
    }

    [Fact]
    public async Task The_tenth_column_of_an_expression_is_not_the_first_and_a_zero()
    {
        // $10 + $1 was 50 + 5.
        Assert.True(await Custom("$10+$1", 10, Input("c1,c2,c3,c4,c5,c6,c7,c8,c9,c10", "5,2,3,4,5,6,7,8,9,10")));

        Assert.EndsWith(",15", File.ReadAllLines(Out)[1]);
    }

    [Fact]
    public async Task An_expression_that_names_a_column_it_was_not_given_is_refused()
    {
        var refusal = await Assert.ThrowsAsync<ValidationException>(() => Custom("$1+$3", 2, Input("c1,c2", "5,2")));

        Assert.Contains("$3", refusal.Message);
    }
}
