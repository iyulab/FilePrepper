using FilePrepper.Tasks.AddColumns;
using FilePrepper.Tasks.BasicStatistics;
using FilePrepper.Tasks.CSVCleaner;
using FilePrepper.Tasks.ColumnInteraction;
using FilePrepper.Tasks.Conditional;
using FilePrepper.Tasks.DataSampling;
using FilePrepper.Tasks.DataTypeConvert;
using FilePrepper.Tasks.DateExtraction;
using FilePrepper.Tasks.DateTimeOps;
using FilePrepper.Tasks.DropDuplicates;
using FilePrepper.Tasks.Explode;
using FilePrepper.Tasks.Expression;
using FilePrepper.Tasks.FillMissingValues;
using FilePrepper.Tasks.FilterRows;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.OneHotEncoding;
using FilePrepper.Tasks.RemoveColumns;
using FilePrepper.Tasks.RenameColumns;
using FilePrepper.Tasks.ReorderColumns;
using FilePrepper.Tasks.ScaleData;
using FilePrepper.Tasks.SplitList;
using FilePrepper.Tasks.StringOps;
using FilePrepper.Tasks.Unpivot;
using FilePrepper.Tasks.ValueReplace;
using FilePrepper.Tasks.WindowOps;
using FilePrepper.Tasks;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>Tasks that make their rows from one row at a time held the whole table while they did.</summary>
[Collection(nameof(MeasuresMemory))]
public sealed class RowByRowTasksTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-rows-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    public static TheoryData<string> Commands => ["filter", "expression", "conditional", "one-hot", "add", "remove", "rename", "reorder", "replace", "convert", "clean", "upper",
        "fill", "fill-back", "interpolate", "scale", "normalize", "date", "datetime", "interact",
        "distinct", "distinct-last", "unpivot", "explode", "split", "stats", "rolling", "sample", "sample-groups", "sample-every"];

    private static Task<bool> Run(string command, string input, string output) => command switch
    {
        "filter" => new FilterRowsTask(NullLogger<FilterRowsTask>.Instance).ExecuteAsync(new TaskContext(new FilterRowsOption
        {
            InputPath = input,
            OutputPath = output,
            Conditions = [new FilterCondition { ColumnName = "a", Operator = FilterOperator.GreaterThan, Value = "1" }],
        })),
        "expression" => new ExpressionTask(NullLogger<ExpressionTask>.Instance).ExecuteAsync(new TaskContext(new ExpressionOption
        {
            InputPath = input,
            OutputPath = output,
            Expressions = [new ColumnExpression { OutputColumnName = "twice", Expression = "a*2" }],
        })),
        "conditional" => new ConditionalTask(NullLogger<ConditionalTask>.Instance).ExecuteAsync(new TaskContext(new ConditionalOption
        {
            InputPath = input,
            OutputPath = output,
            OutputColumn = "big",
            Conditions = ["a > 1 : yes"],
            ElseValue = "no",
        })),
        "add" => new AddColumnsTask(NullLogger<AddColumnsTask>.Instance).ExecuteAsync(new TaskContext(new AddColumnsOption
        {
            InputPath = input,
            OutputPath = output,
            NewColumns = new() { ["n"] = "7" },
        })),
        "remove" => new RemoveColumnsTask(NullLogger<RemoveColumnsTask>.Instance).ExecuteAsync(new TaskContext(new RemoveColumnsOption
        {
            InputPath = input,
            OutputPath = output,
            RemoveColumns = ["a"],
        })),
        "rename" => Rename(input, output, new() { ["a"] = "k", ["k"] = "a" }),
        "reorder" => new ReorderColumnsTask(NullLogger<ReorderColumnsTask>.Instance).ExecuteAsync(new TaskContext(new ReorderColumnsOption
        {
            InputPath = input,
            OutputPath = output,
            Order = ["k"],
        })),
        "replace" => new ValueReplaceTask(NullLogger<ValueReplaceTask>.Instance).ExecuteAsync(new TaskContext(new ValueReplaceOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["k"],
            ReplaceMethods = [new() { ColumnName = "k", Replacements = new() { ["x"] = "z" } }],
        })),
        "convert" => new DataTypeConvertTask(NullLogger<DataTypeConvertTask>.Instance).ExecuteAsync(new TaskContext(new DataTypeConvertOption
        {
            InputPath = input,
            OutputPath = output,
            Conversions = [new() { ColumnName = "a", TargetType = DataType.Decimal }],
        })),
        "clean" => new CSVCleanerTask(NullLogger<CSVCleanerTask>.Instance).ExecuteAsync(new TaskContext(new CSVCleanerOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["a"],
        })),
        "upper" => new StringTask(NullLogger<StringTask>.Instance).ExecuteAsync(new TaskContext(new StringOption
        {
            InputPath = input,
            OutputPath = output,
            Mode = StringMode.Upper,
            Column = "k",
            OutputColumn = "K",
        })),
        "fill" => Fill(input, output, FillMethod.Mean),
        "fill-back" => Fill(input, output, FillMethod.BackwardFill),
        "interpolate" => Fill(input, output, FillMethod.LinearInterpolation),
        "scale" => new ScaleDataTask(NullLogger<ScaleDataTask>.Instance).ExecuteAsync(new TaskContext(new ScaleDataOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["a"],
            ScaleColumns = [new() { ColumnName = "a", Method = ScaleMethod.MinMax }],
        })),
        "normalize" => new NormalizeDataTask(NullLogger<NormalizeDataTask>.Instance).ExecuteAsync(new TaskContext(new NormalizeDataOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["a"],
            Method = NormalizationMethod.MinMax,
        })),
        "date" => new DateExtractionTask(NullLogger<DateExtractionTask>.Instance).ExecuteAsync(new TaskContext(new DateExtractionOption
        {
            InputPath = input,
            OutputPath = output,
            Extractions = [new() { SourceColumn = "k", Components = [DateComponent.Year], OutputColumnTemplate = "{column}_{component}" }],
            IgnoreErrors = true,
        })),
        "datetime" => new DateTimeTask(NullLogger<DateTimeTask>.Instance).ExecuteAsync(new TaskContext(new DateTimeOption
        {
            InputPath = input,
            OutputPath = output,
            Column = "a",
            Mode = DateTimeMode.ParseExcel,
            OutputFormat = "yyyy-MM-dd",
        })),
        "interact" => new ColumnInteractionTask(NullLogger<ColumnInteractionTask>.Instance).ExecuteAsync(new TaskContext(new ColumnInteractionOption
        {
            InputPath = input,
            OutputPath = output,
            SourceColumns = ["k", "a"],
            Operation = OperationType.Concat,
            OutputColumn = "ka",
        })),
        "distinct" => Distinct(input, output, keepFirst: true),
        "distinct-last" => Distinct(input, output, keepFirst: false),
        "unpivot" => new UnpivotTask(NullLogger<UnpivotTask>.Instance).ExecuteAsync(new TaskContext(new UnpivotOption
        {
            InputPath = input,
            OutputPath = output,
            ColumnGroups = [new() { Columns = ["a"] }, new() { Columns = ["k"] }],
            IndexColumnName = "from",
            ValueColumnNames = ["cell"],
        })),
        "explode" => new ExplodeTask(NullLogger<ExplodeTask>.Instance).ExecuteAsync(new TaskContext(new ExplodeOption
        {
            InputPath = input,
            OutputPath = output,
            Columns = ["l"],
        })),
        "split" => new SplitListTask(NullLogger<SplitListTask>.Instance).ExecuteAsync(new TaskContext(new SplitListOption
        {
            InputPath = input,
            OutputPath = output,
            Columns = ["l"],
        })),
        "stats" => new BasicStatisticsTask(NullLogger<BasicStatisticsTask>.Instance).ExecuteAsync(new TaskContext(new BasicStatisticsOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["a"],
            Statistics = [StatisticType.Mean, StatisticType.PercentRank],
        })),
        "rolling" => new WindowTask(NullLogger<WindowTask>.Instance).ExecuteAsync(new TaskContext(new WindowOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["a"],
            Type = WindowType.Rolling,
            WindowSize = 2,
            Method = AggregationMethod.Sum,
        })),
        "sample" => Sample(input, output, new() { Method = SamplingMethod.Random, SampleSize = 1, Seed = 1 }),
        "sample-groups" => Sample(input, output, new() { Method = SamplingMethod.Stratified, SampleSize = 0.01, StratifyColumn = "k", Seed = 1 }),
        "sample-every" => Sample(input, output, new() { Method = SamplingMethod.Systematic, SampleSize = 1, SystematicInterval = 2 }),
        _ => new OneHotEncodingTask(NullLogger<OneHotEncodingTask>.Instance).ExecuteAsync(new TaskContext(new OneHotEncodingOption
        {
            InputPath = input,
            OutputPath = output,
            TargetColumns = ["k"],
        })),
    };

    private static Task<bool> Distinct(string input, string output, bool keepFirst) =>
        new DropDuplicatesTask(NullLogger<DropDuplicatesTask>.Instance).ExecuteAsync(new TaskContext(new DropDuplicatesOption
        {
            InputPath = input,
            OutputPath = output,
            SubsetColumnsOnly = true,
            TargetColumns = ["k"],
            KeepFirst = keepFirst,
        }));

    private static Task<bool> Sample(string input, string output, DataSamplingOption option)
    {
        (option.InputPath, option.OutputPath) = (input, output);
        return new DataSamplingTask(NullLogger<DataSamplingTask>.Instance).ExecuteAsync(new TaskContext(option));
    }

    private static Task<bool> Fill(string input, string output, params FillMethod[] methods) =>
        new FillMissingValuesTask(NullLogger<FillMissingValuesTask>.Instance).ExecuteAsync(new TaskContext(new FillMissingValuesOption
        {
            InputPath = input,
            OutputPath = output,
            FillMethods = [.. methods.Select(method => new ColumnFillMethod { ColumnName = "a", Method = method })],
        }));

    private static Task<bool> Rename(string input, string output, Dictionary<string, string> names) =>
        new RenameColumnsTask(NullLogger<RenameColumnsTask>.Instance).ExecuteAsync(new TaskContext(new RenameColumnsOption
        {
            InputPath = input,
            OutputPath = output,
            RenameMap = names,
        }));

    [Theory]
    [InlineData("add", "a,k,n", "1,x,7", "2,y,7", "3,x,7")]
    [InlineData("remove", "k", "x", "y", "x")]
    [InlineData("rename", "k,a", "1,x", "2,y", "3,x")]
    [InlineData("reorder", "k,a", "x,1", "y,2", "x,3")]
    [InlineData("replace", "a,k", "1,z", "2,y", "3,z")]
    [InlineData("convert", "a,k", "1.0,x", "2.0,y", "3.0,x")]
    [InlineData("clean", "a,k", "1,x", "2,y", "3,x")]
    [InlineData("upper", "a,k,K", "1,x,X", "2,y,Y", "3,x,X")]
    [InlineData("filter", "a,k", "2,y", "3,x")]
    [InlineData("expression", "a,k,twice", "1,x,2", "2,y,4", "3,x,6")]
    [InlineData("conditional", "a,k,big", "1,x,no", "2,y,yes", "3,x,yes")]
    [InlineData("one-hot", "a,k_x,k_y", "1,1,0", "2,0,1", "3,1,0")]
    [InlineData("fill", "a,k", "1,x", "2,y", "3,x")]
    [InlineData("scale", "a,k", "0,x", "0.5,y", "1,x")]
    [InlineData("normalize", "a,k", "0,x", "0.5,y", "1,x")]
    [InlineData("date", "a,k,k_Year", "1,x,", "2,y,", "3,x,")]
    [InlineData("datetime", "a,k", "1899-12-31,x", "1900-01-01,y", "1900-01-02,x")]
    [InlineData("interact", "a,k,ka", "1,x,x1", "2,y,y2", "3,x,x3")]
    [InlineData("distinct", "a,k", "1,x", "2,y")]
    [InlineData("distinct-last", "a,k", "2,y", "3,x")]
    [InlineData("unpivot", "from,cell", "1,1", "2,x", "1,2", "2,y", "1,3", "2,x")]
    [InlineData("stats", "a,k,a_stat_Mean,a_stat_PercentRank", "1,x,2,0", "2,y,2,50", "3,x,2,100")]
    [InlineData("rolling", "a,k,a_rolling", "1,x,1", "2,y,3", "3,x,5")]
    [InlineData("sample-every", "a,k", "1,x", "3,x")]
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
    [InlineData(new[] { FillMethod.ForwardFill }, "", "1", "1", "4", "x", "9", "9")]
    [InlineData(new[] { FillMethod.BackwardFill }, "1", "1", "4", "4", "x", "9", "")]
    [InlineData(new[] { FillMethod.LinearInterpolation }, "", "1", "2.5", "4", "6.5", "9", "")]
    [InlineData(new[] { FillMethod.Mode }, "1", "1", "1", "4", "x", "9", "1")]
    [InlineData(new[] { FillMethod.ForwardFill, FillMethod.BackwardFill }, "1", "1", "1", "4", "x", "9", "9")]
    [InlineData(new[] { FillMethod.BackwardFill, FillMethod.Median }, "1", "1", "4", "4", "4", "9", "4")] // of 1, 1, 4, 4, 9
    public async Task Fills_of_one_column_follow_each_other_whatever_the_file(FillMethod[] methods, params string[] expected)
    {
        string[] cells = ["", "1", "", "4", "x", "9", ""];
        var csv = Path.Combine(_dir, "t.csv");
        var json = Path.Combine(_dir, "t.json");
        var fromJson = Path.Combine(_dir, "j.csv");
        File.WriteAllLines(csv, cells.Select((cell, i) => $"{i},{cell}").Prepend("k,a"));
        File.WriteAllText(json, "[" + string.Join(",", cells.Select((cell, i) => $"{{\"k\":\"{i}\",\"a\":\"{cell}\"}}")) + "]");

        Assert.True(await Fill(csv, csv, methods));
        Assert.True(await Fill(json, fromJson, methods));

        Assert.Equal(expected.Select((cell, i) => $"{i},{cell}").Prepend("k,a"), File.ReadAllLines(csv));
        Assert.Equal(File.ReadAllLines(csv), File.ReadAllLines(fromJson));
    }

    [Fact]
    public async Task A_new_name_that_another_column_has_is_refused_and_nothing_is_written()
    {
        // The two columns became one, and the values of "a" were gone.
        var input = Path.Combine(_dir, "in.csv");
        var output = Path.Combine(_dir, "out.csv");
        File.WriteAllText(input, "a,k\n1,x\n");

        var refusal = await Assert.ThrowsAsync<ValidationException>(() => Rename(input, output, new() { ["a"] = "k" }));

        Assert.Contains("k", refusal.Message);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task Reordering_a_file_without_a_header_line_writes_none()
    {
        var input = Path.Combine(_dir, "in.csv");
        var output = Path.Combine(_dir, "out.csv");
        File.WriteAllText(input, "1,x\n2,y\n");

        Assert.True(await new ReorderColumnsTask(NullLogger<ReorderColumnsTask>.Instance).ExecuteAsync(new TaskContext(
            new ReorderColumnsOption { InputPath = input, OutputPath = output, HasHeader = false, Order = ["1"] })));

        Assert.Equal(["x,1", "y,2"], File.ReadAllLines(output));
    }

    [Theory]
    [InlineData("explode", "a,l,k", "1,5,x", "1,6,x", "2,7,y", "2,,y")]
    [InlineData("split", "a,l.0,l.1,k", "1,5,6,x", "2,7,,y")]
    public async Task Lists_are_taken_apart_the_same_from_csv_and_json(string command, params string[] expected)
    {
        var csv = Path.Combine(_dir, "t.csv");
        var json = Path.Combine(_dir, "t.json");
        var fromJson = Path.Combine(_dir, "j.csv");
        File.WriteAllText(csv, "a,l,k\n1,\"[5,6]\",x\n2,\"[7,null]\",y\n");
        File.WriteAllText(json, """[{"a":"1","l":"[5,6]","k":"x"},{"a":"2","l":"[7,null]","k":"y"}]""");

        Assert.True(await Run(command, csv, csv));
        Assert.True(await Run(command, json, fromJson));

        Assert.Equal(expected, File.ReadAllLines(csv));
        Assert.Equal(expected, File.ReadAllLines(fromJson));
    }

    [Theory]
    [InlineData("t.csv", "a,k\n,\n,\n")]
    [InlineData("t.json", """[{"a":"","k":""},{"a":"","k":""}]""")]
    public async Task Unpivoting_rows_that_are_all_empty_still_gives_the_long_columns(string name, string table)
    {
        // The output was headed as the input: "a,k".
        var input = Path.Combine(_dir, name);
        var output = Path.Combine(_dir, "out.csv");
        File.WriteAllText(input, table);

        Assert.True(await Run("unpivot", input, output));

        Assert.Equal(["from,cell"], File.ReadAllLines(output));
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public async Task What_is_alive_at_once_does_not_follow_the_rows(string command)
    {
        // 40,000 rows of 62 cells were over 150 MB held by name.
        var input = Path.Combine(_dir, "in.csv");
        var output = Path.Combine(_dir, "out.csv");
        var cells = string.Concat(Enumerable.Repeat(",0.123456", 60));
        File.WriteAllLines(input, Enumerable.Range(0, 40_000).Select(i => $"{i},{(i % 2 == 0 ? "x" : "y")},[1]{cells}")
            .Prepend("a,k,l" + string.Concat(Enumerable.Range(0, 60).Select(i => $",c{i}"))));

        var before = GC.GetTotalMemory(forceFullCollection: true);
        long most = 0;
        var running = Task.Run(() => Run(command, input, output));
        while (await Task.WhenAny(running, Task.Delay(10)) != running)
            most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - before);

        Assert.True(await running);
        Assert.Equal(1 + command switch
        {
            "filter" => 39_998,
            "distinct" or "distinct-last" => 2,
            "unpivot" => 79_999, // the row of a 0 is taken for an empty one
            "sample" => 1,
            "sample-groups" => 400,
            "sample-every" => 20_000,
            _ => 40_000,
        }, File.ReadLines(output).Count());
        Assert.True(most < 20_000_000, $"{most:N0} bytes alive at once");
    }
}
