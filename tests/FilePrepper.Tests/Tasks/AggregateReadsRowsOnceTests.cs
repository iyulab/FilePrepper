using FilePrepper.Tasks;
using FilePrepper.Tasks.Aggregate;
using FilePrepper.Tasks.WindowOps;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// <c>aggregate</c> held every cell of its input, about 1 KB a row, so a child table of some ten million rows did not fit in
/// memory whatever the number of groups. It now keeps running values per group.
/// </summary>
[Collection(nameof(MeasuresMemory))]
public class AggregateReadsRowsOnceTests : TaskBaseTest<AggregateTask>
{
    public AggregateReadsRowsOnceTests(ITestOutputHelper output) : base(output)
    {
    }

    private static AggregateColumn Of(string column, AggregationMethod function, string output) =>
        new() { ColumnName = column, Function = function, OutputColumnName = output };

    private AggregateOption OptionsFor(params AggregateColumn[] aggregates) => new()
    {
        InputPath = _testInputPath,
        OutputPath = _testOutputPath,
        GroupByColumns = ["g"],
        AggregateColumns = [.. aggregates],
    };

    private string[] Run(AggregateOption options)
    {
        Assert.True(new AggregateTask(_mockLogger.Object).Execute(new TaskContext(options)));
        return File.ReadAllLines(options.OutputPath!);
    }

    [Fact]
    public void Memory_allocated_per_row_does_not_grow_with_the_columns_that_are_not_asked_for()
    {
        long AllocatedWith(int otherColumns)
        {
            var rest = string.Concat(Enumerable.Repeat(",0.125", otherColumns));
            var names = string.Concat(Enumerable.Range(0, otherColumns).Select(i => $",c{i}"));
            File.WriteAllLines(_testInputPath, Enumerable.Range(0, 20_000).Select(i => $"{i % 10},{i}{rest}").Prepend($"g,v{names}"));
            var options = OptionsFor(Of("v", AggregationMethod.Sum, "s"));
            Run(options);
            var before = GC.GetTotalAllocatedBytes(precise: true);
            Run(options);
            return GC.GetTotalAllocatedBytes(precise: true) - before;
        }

        var narrow = AllocatedWith(0);
        var wide = AllocatedWith(30);

        // Holding the cells costs some 60 bytes each: 30 more columns of 20,000 rows were 36 MB and more.
        Assert.True(wide - narrow < 5_000_000, $"{narrow:N0} bytes with no other column, {wide:N0} with 30");
    }

    [Fact]
    public void Every_function_of_one_column_in_the_order_the_groups_appear()
    {
        WriteTestFileLines("g,v", "b,4", "a,-1.5", "b,", "a,2", "b,1", "c,");

        Assert.Equal(
            ["g,s,m,n,lo,hi", "b,5,2.5,2,1,4", "a,0.5,0.25,2,-1.5,2", "c,,,0,,"],
            Run(OptionsFor(
                Of("v", AggregationMethod.Sum, "s"), Of("v", AggregationMethod.Mean, "m"), Of("v", AggregationMethod.Count, "n"),
                Of("v", AggregationMethod.Min, "lo"), Of("v", AggregationMethod.Max, "hi"))));
    }

    [Fact]
    public void A_cell_left_out_is_counted_once_however_many_functions_read_its_column()
    {
        WriteTestFileLines("g,v", "a,1", "a,x");

        Run(OptionsFor(Of("v", AggregationMethod.Sum, "s"), Of("v", AggregationMethod.Max, "hi")));

        _mockLogger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".StartsWith("1 cell(s) of column 'v'", StringComparison.Ordinal)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public void A_file_without_a_header_line_keeps_its_first_row()
    {
        WriteTestFileLines("a,1", "a,2", "b,5");
        var options = OptionsFor(Of("1", AggregationMethod.Sum, "s"));
        options.GroupByColumns = ["0"];
        options.HasHeader = false;

        Assert.Equal(["a,3", "b,5"], Run(options));
    }

    [Fact]
    public void Rows_before_the_header_are_skipped()
    {
        WriteTestFileLines("a title,", "g,v", "a,1", "a,2");
        var options = OptionsFor(Of("v", AggregationMethod.Sum, "s"));
        options.SkipRows = 1;

        Assert.Equal(["g,s", "a,3"], Run(options));
    }

    [Fact]
    public void One_syllable_written_two_ways_is_one_group()
    {
        var whole = "\uC11C";
        WriteTestFileLines("g,v", $"{whole},1", $"{whole.Normalize(System.Text.NormalizationForm.FormD)},2");

        Assert.Equal(["g,s", $"{whole},3"], Run(OptionsFor(Of("v", AggregationMethod.Sum, "s"))));
    }

    [Fact]
    public void A_table_with_no_rows_comes_out_with_the_columns_of_the_aggregate()
    {
        WriteTestFileLines("g,v");

        Assert.Equal(["g,s"], Run(OptionsFor(Of("v", AggregationMethod.Sum, "s"))));
    }

    [Fact]
    public void A_repeated_column_name_and_a_missing_column_are_still_refused()
    {
        WriteTestFileLines("g,v,v", "a,1,2");
        Assert.Throws<InvalidDataException>(() => Run(OptionsFor(Of("v", AggregationMethod.Sum, "s"))));

        WriteTestFileLines("g,v", "a,1");
        var missing = Assert.ThrowsAny<Exception>(() => Run(OptionsFor(Of("w", AggregationMethod.Sum, "s"))));
        Assert.Contains("Column 'w' not found", missing.Message, StringComparison.Ordinal);
    }
}
