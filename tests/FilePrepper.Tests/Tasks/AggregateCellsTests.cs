using FilePrepper.Tasks;
using FilePrepper.Tasks.Aggregate;
using FilePrepper.Tasks.WindowOps;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// Two ways <c>aggregate</c> answered wrongly without a word. It read <c>1,5</c> as 15 and left a cell like <c>x</c> out of the sum
/// with nothing said (the other numeric commands say which cells they left out); and it joined a row's group values with <c>|</c> and
/// split them again, so a value holding a <c>|</c> broke its group and ("a|b","c") was the group of ("a","b|c").
/// </summary>
public class AggregateCellsTests : TaskBaseTest<AggregateTask>
{
    public AggregateCellsTests(ITestOutputHelper output) : base(output)
    {
    }

    private string[] Run(string[] groupBy, string[] lines, AggregationMethod function = AggregationMethod.Sum, string? orderBy = null)
    {
        WriteTestFileLines(lines);
        var options = new AggregateOption
        {
            InputPath = _testInputPath,
            OutputPath = _testOutputPath,
            GroupByColumns = groupBy,
            AggregateColumns = [new AggregateColumn { ColumnName = "v", Function = function, OutputColumnName = "total" }],
            OrderByColumn = orderBy,
        };

        Assert.True(new AggregateTask(_mockLogger.Object).Execute(new TaskContext(options)));
        return ReadOutputFileLines();
    }

    [Fact]
    public void A_cell_that_is_not_a_number_is_left_out_and_named_in_a_warning()
    {
        var lines = Run(["g"], ["g,v", "a,1", "a,\"1,5\"", "a,x", "a,", "b,4"]);

        Assert.Equal(["g,total", "a,1", "b,4"], lines);
        _mockLogger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("2 cell(s) of column 'v' are not numbers", StringComparison.Ordinal) && $"{state}".Contains("first: '1,5'", StringComparison.Ordinal)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public void A_group_value_holding_the_old_separator_stays_one_group_and_apart_from_its_lookalike()
    {
        var lines = Run(["g", "h"], ["g,h,v", "a|b,c,1", "a|b,c,2", "a,b|c,10", "a,b|c,20"]);

        Assert.Equal(["g,h,total", "a|b,c,3", "a,b|c,30"], lines);
    }

    [Fact]
    public void A_group_with_no_values_counts_zero_and_has_no_sum()
    {
        string[] lines = ["g,v", "a,1", "a,2", "b,", "b,"];

        Assert.Equal(["g,total", "a,2", "b,0"], Run(["g"], lines, AggregationMethod.Count));
        Assert.Equal(["g,total", "a,3", "b,"], Run(["g"], lines, AggregationMethod.Sum));
    }

    [Fact]
    public void A_count_counts_the_cells_that_hold_something_not_only_numbers()
    {
        // As a count of orders by their dates: the dates are no numbers, and each one is an order.
        Assert.Equal(["g,total", "a,2", "b,1"], Run(["g"], ["g,v", "a,2026-01-02", "a,2026-01-05", "b,x", "b,"], AggregationMethod.Count));
    }

    [Fact]
    public void The_functions_of_a_window_are_the_functions_of_a_group()
    {
        string[] lines = ["g,v", "a,1", "a,2", "a,6", "b,5"];

        Assert.Equal(["g,total", "a,2", "b,5"], Run(["g"], lines, AggregationMethod.Median));
        Assert.Equal(["g,total", "a,7", "b,0"], Run(["g"], lines, AggregationMethod.Var));   // a sample: (4 + 1 + 9) / 2, and 0 for one value
        Assert.Equal(["g,total", "a,2.6457513110645907", "b,0"], Run(["g"], lines, AggregationMethod.Std));
    }

    [Fact]
    public void The_first_and_the_last_are_cells_as_written_in_the_files_order()
    {
        string[] lines = ["g,v", "a,", "a,north", "a,2026-01-05", "a,", "b,", "b,"];

        Assert.Equal(["g,total", "a,north", "b,"], Run(["g"], lines, AggregationMethod.First));
        Assert.Equal(["g,total", "a,2026-01-05", "b,"], Run(["g"], lines, AggregationMethod.Last));
    }

    [Fact]
    public void An_order_column_says_which_row_is_first_and_last()
    {
        // By number (10 after 9, which text order would not give), by date, and a row with an empty order cell is neither.
        string[] byNumber = ["g,t,v", "a,10,late", "a,9,early", "a,,unordered"];
        Assert.Equal(["g,total", "a,early"], Run(["g"], byNumber, AggregationMethod.First, orderBy: "t"));
        Assert.Equal(["g,total", "a,late"], Run(["g"], byNumber, AggregationMethod.Last, orderBy: "t"));

        string[] byDate = ["g,t,v", "a,2026-02-01,second", "a,2026-01-15,first"];
        Assert.Equal(["g,total", "a,first"], Run(["g"], byDate, AggregationMethod.First, orderBy: "t"));
        Assert.Equal(["g,total", "a,second"], Run(["g"], byDate, AggregationMethod.Last, orderBy: "t"));
    }

    [Fact]
    public void A_group_with_no_order_cell_at_all_goes_by_the_files_order()
    {
        string[] lines = ["g,t,v", "a,,one", "a,,two", "b,3,three", "b,,four"];

        Assert.Equal(["g,total", "a,one", "b,three"], Run(["g"], lines, AggregationMethod.First, orderBy: "t"));
        Assert.Equal(["g,total", "a,two", "b,three"], Run(["g"], lines, AggregationMethod.Last, orderBy: "t"));
    }

    [Fact]
    public void The_order_is_of_one_kind_for_every_group()
    {
        // "x" makes the column text, where 10 comes before 9 - in the group that holds it and in the one that does not.
        string[] lines = ["g,t,v", "a,9,nine", "a,10,ten", "b,9,nine", "b,10,ten", "b,x,", "c,9,nine", "c,9,again"];

        Assert.Equal(["g,total", "a,ten", "b,ten", "c,nine"], Run(["g"], lines, AggregationMethod.First, orderBy: "t"));
        Assert.Equal(["g,total", "a,nine", "b,nine", "c,again"], Run(["g"], lines, AggregationMethod.Last, orderBy: "t"));
    }

    [Theory]
    [InlineData("mean", AggregationMethod.Mean)]
    [InlineData("Average", AggregationMethod.Mean)]
    [InlineData("AVG", AggregationMethod.Mean)]
    [InlineData("median", AggregationMethod.Median)]
    [InlineData(" Last ", AggregationMethod.Last)]
    public void A_function_is_named_in_any_case_and_average_is_the_mean(string name, AggregationMethod expected)
    {
        Assert.True(Aggregations.TryParse(name, out var method));
        Assert.Equal(expected, method);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("mode")]
    [InlineData("")]
    public void A_name_that_is_no_function_is_refused(string name) => Assert.False(Aggregations.TryParse(name, out _));
}
