using FilePrepper.Tasks;
using FilePrepper.Tasks.Conditional;
using FilePrepper.Tasks.Expression;
using FilePrepper.Tasks.FilterRows;
using FilePrepper.Tasks.OneHotEncoding;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>Tasks that make one row from one row held the whole table while they did.</summary>
[Collection(nameof(MeasuresMemory))]
public sealed class RowByRowTasksTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-rows-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    public static TheoryData<string> Commands => ["filter", "expression", "conditional", "one-hot"];

    private static Task<bool> Run(string command, string input, string output) => command switch
    {
        "filter" => new FilterRowsTask(NullLogger<FilterRowsTask>.Instance).ExecuteAsync(new TaskContext(new FilterRowsOption
        {
            InputPath = input, OutputPath = output,
            Conditions = [new FilterCondition { ColumnName = "a", Operator = FilterOperator.GreaterThan, Value = "1" }],
        })),
        "expression" => new ExpressionTask(NullLogger<ExpressionTask>.Instance).ExecuteAsync(new TaskContext(new ExpressionOption
        {
            InputPath = input, OutputPath = output,
            Expressions = [new ColumnExpression { OutputColumnName = "twice", Expression = "a*2" }],
        })),
        "conditional" => new ConditionalTask(NullLogger<ConditionalTask>.Instance).ExecuteAsync(new TaskContext(new ConditionalOption
        {
            InputPath = input, OutputPath = output, OutputColumn = "big", Conditions = ["a > 1 : yes"], ElseValue = "no",
        })),
        _ => new OneHotEncodingTask(NullLogger<OneHotEncodingTask>.Instance).ExecuteAsync(new TaskContext(new OneHotEncodingOption
        {
            InputPath = input, OutputPath = output, TargetColumns = ["k"],
        })),
    };

    [Theory]
    [InlineData("filter", "a,k", "2,y", "3,x")]
    [InlineData("expression", "a,k,twice", "1,x,2", "2,y,4", "3,x,6")]
    [InlineData("conditional", "a,k,big", "1,x,no", "2,y,yes", "3,x,yes")]
    [InlineData("one-hot", "a,k_x,k_y", "1,1,0", "2,0,1", "3,1,0")]
    public async Task The_output_may_be_the_input_and_reads_the_same_from_json(string command, params string[] expected)
    {
        var csv = Path.Combine(_dir, "t.csv");
        var json = Path.Combine(_dir, "t.json");
        var fromJson = Path.Combine(_dir, "j.csv");
        File.WriteAllText(csv, "a,k\n1,x\n2,y\n3,x\n");
        File.WriteAllText(json, """[{"a":"1","k":"x"},{"a":"2","k":"y"},{"a":"3","k":"x"}]""");

        Assert.True(await Run(command, csv, csv));
        Assert.True(await Run(command, json, fromJson));

        Assert.Equal(expected, File.ReadAllLines(csv));
        Assert.Equal(expected, File.ReadAllLines(fromJson));
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public async Task What_is_alive_at_once_does_not_follow_the_rows(string command)
    {
        // 40,000 rows of 62 cells were over 150 MB held by name.
        var input = Path.Combine(_dir, "in.csv");
        var output = Path.Combine(_dir, "out.csv");
        var cells = string.Concat(Enumerable.Repeat(",0.123456", 60));
        File.WriteAllLines(input, Enumerable.Range(0, 40_000).Select(i => $"{i},{(i % 2 == 0 ? "x" : "y")}{cells}")
            .Prepend("a,k" + string.Concat(Enumerable.Range(0, 60).Select(i => $",c{i}"))));

        var before = GC.GetTotalMemory(forceFullCollection: true);
        long most = 0;
        var running = Task.Run(() => Run(command, input, output));
        while (await Task.WhenAny(running, Task.Delay(10)) != running)
            most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - before);

        Assert.True(await running);
        Assert.Equal(command == "filter" ? 39_999 : 40_001, File.ReadLines(output).Count());
        Assert.True(most < 20_000_000, $"{most:N0} bytes alive at once");
    }
}
