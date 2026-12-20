using System.Text.Json;
using AwesomeAssertions;
using FilePrepper.CLI.Commands;
using FilePrepper.Utils;
using Spectre.Console;

namespace FilePrepper.CLI.Tests;

/// <summary>
/// <c>--json</c>: every command answers with one document in one shape, whose counts are those of the files, whether the run worked or not.
/// </summary>
public class JsonRunTests : CommandTestBase
{
    public static TheoryData<string> CommandNames() => EveryCommandRunsTests.CommandNames();

    private async Task<(int Exit, JsonElement Document)> RunAsync(string name, params string[] arguments)
    {
        var said = new StringWriter();
        var previous = AnsiConsole.Console;
        try
        {
            AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Out = new AnsiConsoleOutput(said),
                Ansi = AnsiSupport.No,
                Interactive = InteractionSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
            });
            var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == name);
            var exit = await RunCommandAsync(command, [.. arguments, "--json"]);
            return (exit, JsonDocument.Parse(said.ToString()).RootElement);
        }
        finally
        {
            AnsiConsole.Console = previous;
        }
    }

    private static string[] Texts(JsonElement list) => [.. list.EnumerateArray().Select(item => item.GetString()!)];

    [Theory]
    [MemberData(nameof(CommandNames))]
    public async Task The_counts_are_those_of_the_files(string name)
    {
        var input = CreateTestCsv("in.csv", EveryCommandRunsTests.Data);
        var output = GetTempPath(name + (name == "convert-format" ? ".json" : ".csv"));
        string[] inputs = name is "merge" or "merge-asof" ? [input, CreateTestCsv("right.csv", EveryCommandRunsTests.Right)] : [input];
        // Two tables of other columns are not stacked.
        string[] arguments = name == "merge" ? ["--type", "Horizontal", "--key-columns", "OrderDate", "--join-type", "Left"] : EveryCommandRunsTests.Cases[name];

        var (exit, run) = await RunAsync(name, ["--input", .. inputs, "--output", output, "--verbose", .. arguments]);

        exit.Should().Be(0);
        run.GetProperty("command").GetString().Should().Be(name);
        run.GetProperty("succeeded").GetBoolean().Should().BeTrue();
        run.GetProperty("exitCode").GetInt32().Should().Be(0);
        Texts(run.GetProperty("errors")).Should().BeEmpty();

        var read = run.GetProperty("inputs").EnumerateArray().ToList();
        read.Select(file => file.GetProperty("path").GetString()).Should().Equal(inputs);
        read[0].GetProperty("rows").GetInt64().Should().Be(6);
        var columnsRead = Texts(read[0].GetProperty("columns"));
        columnsRead.Should().Equal("Id", "Name", "Price", "Quantity", "Category", "OrderDate", "Tags", "Sizes", "Const", "Amount");
        if (inputs.Length == 2)
        {
            read[1].GetProperty("rows").GetInt64().Should().Be(2);
            columnsRead = [.. columnsRead, .. Texts(read[1].GetProperty("columns"))];
        }

        var (rows, headers) = await ReadTableAsync(output);
        var written = run.GetProperty("output");
        written.GetProperty("path").GetString().Should().Be(output);
        written.GetProperty("rows").GetInt64().Should().Be(rows.Count);
        written.GetProperty("columns").EnumerateArray().Select(c => (c.GetProperty("name").GetString()!, c.GetProperty("empty").GetInt64()))
            .Should().Equal(headers.Select(h => (h, rows.LongCount(row => string.IsNullOrWhiteSpace(row.GetValueOrDefault(h))))));
        Texts(run.GetProperty("columnsAdded")).Should().Equal(headers.Except(columnsRead));
        Texts(run.GetProperty("columnsRemoved")).Should().Equal(columnsRead.Distinct().Except(headers));
    }

    private static async Task<(List<Dictionary<string, string>> Rows, List<string> Headers)> ReadTableAsync(string path)
    {
        if (path.EndsWith(".json", StringComparison.Ordinal))
            return await JsonUtils.ReadJsonFileAsync(path);

        using var reader = new StreamReader(path);
        using var csv = CsvHelper.CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: false));
        csv.Read();
        string[] Cells() => [.. Enumerable.Range(0, csv.FieldCount).Select(i => csv.GetString(i))];
        var headers = Cells().ToList();
        var rows = new List<Dictionary<string, string>>();
        while (csv.Read())
            rows.Add(headers.Zip(Cells()).ToDictionary(cell => cell.First, cell => cell.Second));
        return (rows, headers);
    }

    [Fact]
    public async Task A_table_without_rows_is_counted_as_having_none()
    {
        var (exit, run) = await RunAsync("filter-rows", "-i", CreateTestCsv("none.csv", "a,b\n"), "-o", GetTempPath("out.csv"), "-c", "a:Equals:1");

        exit.Should().Be(0);
        run.GetProperty("inputs")[0].GetProperty("rows").GetInt64().Should().Be(0);
        run.GetProperty("output").GetProperty("rows").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task A_file_given_twice_is_read_twice()
    {
        var input = CreateTestCsv("twice.csv", "a,b\n1,2\n3,4\n");

        var (exit, run) = await RunAsync("merge", "-i", input, input, "-o", GetTempPath("out.csv"), "--type", "Vertical");

        exit.Should().Be(0);
        run.GetProperty("inputs").GetArrayLength().Should().Be(2);
        run.GetProperty("output").GetProperty("rows").GetInt64().Should().Be(4);
    }

    [Fact]
    public async Task A_window_refusal_may_have_brackets_in_it()
    {
        var (exit, run) = await RunAsync("window", "-i", CreateTestCsv("in.csv", "a\n1\n"), "-o", GetTempPath("out.csv"), "--type", "rolling", "--method", "[best]", "--columns", "a");

        exit.Should().NotBe(0);
        Texts(run.GetProperty("errors")).Should().ContainSingle(error => error.Contains("[best]"));
    }

    [Fact]
    public async Task A_run_that_fails_says_why_and_that_nothing_was_written()
    {
        var (exit, run) = await RunAsync("normalize", "-i", CreateTestCsv("in.csv", "a,b\n1,2\n"), "-o", GetTempPath("out.csv"), "-c", "nope", "-m", "MinMax");

        exit.Should().NotBe(0);
        run.GetProperty("succeeded").GetBoolean().Should().BeFalse();
        run.GetProperty("exitCode").GetInt32().Should().Be(exit);
        run.GetProperty("output").ValueKind.Should().Be(JsonValueKind.Null);
        Texts(run.GetProperty("errors")).Should().ContainSingle(error => error.Contains("Column 'nope' not found"));
    }

    [Fact]
    public async Task An_argument_the_command_checks_itself_is_named()
    {
        var (exit, run) = await RunAsync("stats", "-i", CreateTestCsv("in.csv", "a,b\n1,2\n"), "-o", GetTempPath("out.csv"), "-c", "a", "-s", "Typo");

        exit.Should().NotBe(0);
        Texts(run.GetProperty("errors")).Should().Contain(error => error.Contains("Invalid statistic: 'Typo'"));
    }

    [Fact]
    public async Task Warnings_of_one_kind_are_one_entry_however_many_cells_they_are_of()
    {
        var input = CreateTestCsv("dates.csv", "day,x\n" + string.Concat(Enumerable.Range(0, 500).Select(i => $"not a day {i},1\n")) + "2024-01-01,1\n");

        var (exit, run) = await RunAsync("extract-date", "-i", input, "-o", GetTempPath("out.csv"), "-e", "day:Year", "--ignore-errors");

        exit.Should().Be(0);
        var warning = run.GetProperty("warnings").EnumerateArray().Should().ContainSingle().Subject;
        warning.GetProperty("count").GetInt64().Should().Be(500);
        warning.GetProperty("messages").GetArrayLength().Should().Be(10);
        run.GetProperty("output").GetProperty("columns").EnumerateArray().Last().GetProperty("empty").GetInt64().Should().Be(500);
    }

    [Fact]
    public async Task Names_that_were_skipped_are_given()
    {
        var (exit, run) = await RunAsync("remove-columns", "-i", CreateTestCsv("in.csv", "a,b\n1,2\n"), "-o", GetTempPath("out.csv"), "-c", "a,nope", "--ignore-missing");

        exit.Should().Be(0);
        Texts(run.GetProperty("namesNotInTheInput")).Should().Equal("nope");
        Texts(run.GetProperty("columnsRemoved")).Should().Equal("a");
        run.GetProperty("report").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void Arguments_that_cannot_be_read_are_refused_in_the_same_shape()
    {
        var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == "normalize");

        var run = JsonDocument.Parse(Program.RefusalAsJson(command.Parse(["--json", "-i", "a.csv"]))).RootElement;

        run.GetProperty("command").GetString().Should().Be("normalize");
        run.GetProperty("succeeded").GetBoolean().Should().BeFalse();
        Texts(run.GetProperty("errors")).Should().Contain(error => error.Contains("--output"));
    }
}
