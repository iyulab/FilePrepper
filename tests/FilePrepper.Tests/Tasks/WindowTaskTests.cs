using FilePrepper.Pipeline;
using FilePrepper.Tasks;
using FilePrepper.Tasks.WindowOps;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// <c>window</c> had no test. Resample wrote a header from its first window's keys, so a column with no value in that
/// window was missing from the file with every later window's values; it divided by zero for <c>0T</c>, dropped rows with
/// no readable time without a word, and wrote a mistyped column as an empty one.
/// </summary>
public class WindowTaskTests : TaskBaseTest<WindowTask>
{
    public WindowTaskTests(ITestOutputHelper output) : base(output)
    {
    }

    private bool Run(WindowType type, string[] columns, string? window = "5T", AggregationMethod method = AggregationMethod.Mean, int windowSize = 3, string timeColumn = "ts")
    {
        var option = new WindowOption
        {
            InputPath = _testInputPath,
            OutputPath = _testOutputPath,
            Type = type,
            Method = method,
            TargetColumns = columns,
            TimeColumn = timeColumn,
            Window = window,
            WindowSize = windowSize
        };
        return new WindowTask(_mockLogger.Object).Execute(new TaskContext(option));
    }

    private void VerifyWarning(string containing) =>
        _mockLogger.Verify(logger => logger.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains(containing, StringComparison.Ordinal)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);

    [Fact]
    public void A_column_with_no_value_in_the_first_window_keeps_its_place_and_its_later_values()
    {
        WriteTestFileLines(
            "ts,v,w",
            "2026-01-01 00:00:00,1,",
            "2026-01-01 00:02:00,2,",
            "2026-01-01 00:06:00,4,60",
            "2026-01-01 00:08:00,5,80");

        Assert.True(Run(WindowType.Resample, ["v", "w"]));

        Assert.Equal(["ts,v,w", "2026-01-01 00:00:00,1.5,", "2026-01-01 00:05:00,4.5,70"], ReadOutputFileLines());
    }

    [Fact]
    public void A_target_with_no_number_anywhere_is_written_empty_and_reported()
    {
        WriteTestFileLines(
            "ts,label",
            "2026-01-01 00:00:00,a",
            "2026-01-01 00:06:00,b");

        Assert.True(Run(WindowType.Resample, ["label"]));

        Assert.Equal(["ts,label", "2026-01-01 00:00:00,", "2026-01-01 00:05:00,"], ReadOutputFileLines());
        VerifyWarning("has no numeric value to aggregate");
    }

    [Fact]
    public void A_target_column_that_does_not_exist_is_refused_not_written_as_an_unexplained_empty_column()
    {
        WriteTestFileLines(
            "ts,v",
            "2026-01-01 00:00:00,1",
            "2026-01-01 00:01:00,2");

        var error = Assert.Throws<ValidationException>(() => Run(WindowType.Rolling, ["nope"], window: null));

        Assert.Contains("Column 'nope' not found in the input file", error.Message);
        Assert.Equal(0, new FileInfo(_testOutputPath).Length);
    }

    [Fact]
    public void The_time_column_of_a_resample_must_exist_too()
    {
        WriteTestFileLines(
            "ts,v",
            "2026-01-01 00:00:00,1");

        var error = Assert.Throws<ValidationException>(() => Run(WindowType.Resample, ["v"], timeColumn: "when"));

        Assert.Contains("Column 'when' not found", error.Message);
    }

    [Fact]
    public void Rows_with_no_readable_time_are_counted_in_a_warning_and_left_out()
    {
        WriteTestFileLines(
            "ts,v",
            "2026-01-01 00:00:00,1",
            "not-a-date,99",
            ",98",
            "2026-01-01 00:02:00,3");

        Assert.True(Run(WindowType.Resample, ["v"]));

        Assert.Equal(["ts,v", "2026-01-01 00:00:00,2"], ReadOutputFileLines());
        VerifyWarning("2 of 4 row(s) left out");
        VerifyWarning("first: data row 2, value 'not-a-date'");
    }

    [Fact]
    public void A_resample_in_which_no_row_has_a_readable_time_is_refused()
    {
        WriteTestFileLines(
            "ts,v",
            "x,1",
            "y,2");

        var error = Assert.Throws<InvalidOperationException>(() => Run(WindowType.Resample, ["v"]));

        Assert.Contains("None of the 2 row(s)", error.Message);
        Assert.Equal(0, new FileInfo(_testOutputPath).Length);
    }

    [Theory]
    [InlineData("0T", "empty")]
    [InlineData("0H", "empty")]
    [InlineData("99999999999D", "too large")]
    [InlineData("5t", "Invalid window format")]
    [InlineData("T", "Invalid window format")]
    [InlineData("-5T", "Invalid window format")]
    public void A_window_that_is_not_a_positive_span_is_a_validation_error(string window, string message)
    {
        var option = new WindowOption { Type = WindowType.Resample, TargetColumns = ["v"], TimeColumn = "ts", Window = window };

        Assert.Contains(option.Validate(), e => e.Contains(message, StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => DataPipeline.FromData([]).Resample("ts", window, AggregationMethod.Mean, ["v"]));
    }

    [Theory]
    [InlineData("5T", "2026-01-01 00:04:00", "2026-01-01 00:05:00")]
    [InlineData("2H", "2026-01-01 01:59:00", "2026-01-01 02:00:00")]
    [InlineData("1D", "2026-01-01 23:59:00", "2026-01-02 00:00:00")]
    public void A_window_is_a_number_of_minutes_hours_or_days(string window, string lastInside, string firstOutside)
    {
        var option = new WindowOption { Type = WindowType.Resample, TargetColumns = ["v"], TimeColumn = "ts", Window = window };
        Assert.DoesNotContain(option.Validate(), e => e.Contains("indow", StringComparison.Ordinal));

        var rows = new List<Dictionary<string, string>>
        {
            new() { ["ts"] = "2026-01-01 00:00:00", ["v"] = "1" },
            new() { ["ts"] = lastInside, ["v"] = "3" },
            new() { ["ts"] = firstOutside, ["v"] = "10" }
        };
        var table = DataPipeline.FromData(rows).Resample("ts", window, AggregationMethod.Sum, ["v"]).ToDataFrame();

        Assert.Equal(["4", "10"], table.GetColumn("v").ToList());
    }

    [Fact]
    public void A_rolling_window_aggregates_the_rows_there_are_so_far_at_the_start_and_skips_blank_cells()
    {
        WriteTestFileLines(
            "ts,v",
            "2026-01-01 00:00:00,1",
            "2026-01-01 00:01:00,",
            "2026-01-01 00:02:00,3",
            "2026-01-01 00:03:00,5");

        Assert.True(Run(WindowType.Rolling, ["v"], window: null, method: AggregationMethod.Sum, windowSize: 3));

        // Row 1: itself. Row 2: the blank adds nothing. Row 3: 1 + (blank) + 3. Row 4: (blank) + 3 + 5 - the blank still takes a place.
        Assert.Equal(
            ["ts,v,v_rolling",
             "2026-01-01 00:00:00,1,1",
             "2026-01-01 00:01:00,,1",
             "2026-01-01 00:02:00,3,4",
             "2026-01-01 00:03:00,5,8"],
            ReadOutputFileLines());
    }

    private bool Roll(int windowSize, int offset = 0, string[]? groups = null, string? time = null) => new WindowTask(_mockLogger.Object).Execute(new TaskContext(new WindowOption
    {
        InputPath = _testInputPath,
        OutputPath = _testOutputPath,
        Type = WindowType.Rolling,
        TargetColumns = ["y"],
        WindowSize = windowSize,
        Offset = offset,
        GroupByColumns = groups ?? [],
        TimeColumn = time
    }));

    private static readonly string[] ThreeSeries =
        ["store,item,day,y", "A,p,1,10", "A,p,2,20", "A,p,3,30", "A,q,1,1", "A,q,2,2", "A,q,3,3", "B,p,1,100", "B,p,2,200", "B,p,3,300"];

    private string[] LastColumn() => [.. ReadOutputFileLines().Skip(1).Select(line => line.Split(',')[^1])];

    [Fact]
    public void A_rolling_window_covers_rows_of_its_own_group_only()
    {
        WriteTestFileLines(ThreeSeries);
        Assert.True(Roll(2, groups: ["store", "item"]));
        Assert.Equal(["10", "15", "25", "1", "1.5", "2.5", "100", "150", "250"], LastColumn());

        // the rows of the series need not stand together, and keep their places
        WriteTestFileLines("store,item,day,y", "A,p,1,10", "B,p,1,100", "A,p,2,20", "B,p,2,200");
        Assert.True(Roll(2, groups: ["store"]));
        Assert.Equal(["A,p,1,10,10", "B,p,1,100,100", "A,p,2,20,15", "B,p,2,200,150"], ReadOutputFileLines().Skip(1));
    }

    [Fact]
    public void Group_cells_that_join_to_the_same_text_are_different_groups()
    {
        WriteTestFileLines("store,item,day,y", "a,bc,1,1", "ab,c,1,3");
        Assert.True(Roll(2, groups: ["store", "item"]));
        Assert.Equal(["1", "3"], LastColumn());
    }

    [Fact]
    public void An_offset_ends_the_window_before_the_row()
    {
        WriteTestFileLines(ThreeSeries);
        Assert.True(Roll(2, offset: 1, groups: ["store", "item"]));
        Assert.Equal(["", "10", "15", "", "1", "1.5", "", "100", "150"], LastColumn());

        Assert.True(Roll(2, offset: 2, groups: ["store", "item"]));
        Assert.Equal(["", "", "10", "", "", "1", "", "", "100"], LastColumn());

        Assert.Contains("Offset cannot be negative", Assert.Throws<ValidationException>(() => Roll(2, offset: -1)).Message);
    }

    [Fact]
    public void A_rolling_window_given_a_time_refuses_a_row_that_goes_back_in_its_group()
    {
        WriteTestFileLines(ThreeSeries);
        Assert.True(Roll(2, groups: ["store", "item"], time: "day"));
        // the second series starts again at day 1
        Assert.Contains("Data row 4 ('1') is earlier than the row before it ('3')", Assert.Throws<InvalidOperationException>(() => Roll(2, time: "day")).Message);

        WriteTestFileLines("store,item,day,y", "A,p,2026-01-10,1", "A,p,2026-01-09,2");
        Assert.True(Roll(2));
        Assert.Throws<InvalidOperationException>(() => Roll(2, time: "day"));
        WriteTestFileLines("store,item,day,y", "A,p,2026-01-09,1", "A,p,soon,2");
        Assert.Contains("no readable time", Assert.Throws<InvalidOperationException>(() => Roll(2, time: "day")).Message);
    }

    [Fact]
    public void Resampling_by_group_gives_each_series_its_own_windows()
    {
        WriteTestFileLines("store,ts,y", "B,2026-01-01 10:00:00,100", "A,2026-01-01 01:00:00,1", "A,2026-01-01 02:00:00,3", "A,2026-01-02 02:00:00,5");
        var option = new WindowOption
        {
            InputPath = _testInputPath,
            OutputPath = _testOutputPath,
            Type = WindowType.Resample,
            TargetColumns = ["y"],
            TimeColumn = "ts",
            Window = "1D",
            GroupByColumns = ["store"]
        };

        Assert.True(new WindowTask(_mockLogger.Object).Execute(new TaskContext(option)));

        Assert.Equal(["store,ts,y", "B,2026-01-01 00:00:00,100", "A,2026-01-01 00:00:00,2", "A,2026-01-02 00:00:00,5"], ReadOutputFileLines());
        option.GroupByColumns = ["y"];
        Assert.Throws<ArgumentException>(() => new WindowTask(_mockLogger.Object).Execute(new TaskContext(option)));
    }
}
