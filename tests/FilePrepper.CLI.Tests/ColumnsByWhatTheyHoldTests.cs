using System.Text.Json;
using FilePrepper.CLI.Commands;
using FilePrepper.Utils;
using AwesomeAssertions;
using Spectre.Console;

namespace FilePrepper.CLI.Tests;

/// <summary>
/// <c>remove-columns --where</c> finds columns by what they hold, and a <c>--report-only</c> run says which columns a removal would take:
/// it asks for no output path and writes no file.
/// </summary>
public class ColumnsByWhatTheyHoldTests : CommandTestBase
{
    private string Table() => CreateTestCsv("held.csv", ["id", "gone", "half", "same", "flag"],
        [["1", "", "x", "k", "1"], ["2", "", "", "k", ""], ["3", " ", "y", "k", "1"], ["4", "v", "", "k", "1"]]);

    private async Task<(int Exit, string Said)> RunSayingAsync(string name, params string[] arguments)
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
            return (await RunCommandAsync(command, arguments), said.ToString());
        }
        finally
        {
            AnsiConsole.Console = previous;
        }
    }

    [Theory]
    [InlineData("missing>0.5", "id,half,same,flag")]
    [InlineData("missing>=0.5", "id,same,flag")]
    [InlineData("distinct<=1", "id,gone,half,flag")]
    [InlineData("distinct = 2", "id,gone,half,same")]
    [InlineData("distinct<=3,missing>=0.5", "id,same,flag")]
    [InlineData("missing>0.9", "id,gone,half,same,flag")]
    public async Task A_column_that_meets_every_condition_is_removed(string where, string left)
    {
        var output = GetTempPath("out.csv");

        var (exit, _) = await RunSayingAsync("remove-columns", "-i", Table(), "-o", output, "--where", where);

        exit.Should().Be(0);
        string.Join(',', ReadCsvWithHeaders(output).Headers).Should().Be(left);
    }

    [Fact]
    public async Task Names_patterns_and_conditions_add_up()
    {
        var output = GetTempPath("out.csv");

        var (exit, said) = await RunSayingAsync("remove-columns", "-i", Table(), "-o", output, "-c", "fl*,same", "--where", "distinct<=1");

        exit.Should().Be(0);
        ReadCsvWithHeaders(output).Headers.Should().Equal("id", "gone", "half");
        said.Should().Contain("Columns removed: 2 of 5, 3 left");
    }

    [Theory]
    [InlineData("missing>50", "from 0 to 1")]
    [InlineData("distinct<few", "with a count")]
    [InlineData("absent>0.5", "is not a condition")]
    [InlineData("missing", "is not a condition")]
    public async Task A_condition_that_cannot_be_read_is_refused_and_says_why(string where, string why)
    {
        ColumnCondition.TryParse(where, out _, out var error).Should().BeFalse();
        error.Should().Contain(why);

        var output = GetTempPath("out.csv");
        (await RunSayingAsync("remove-columns", "-i", Table(), "-o", output, "--where", where)).Exit.Should().NotBe(0);
        FileExists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Conditions_are_refused_on_a_table_without_rows()
    {
        var output = GetTempPath("out.csv");

        (await RunSayingAsync("remove-columns", "-i", CreateTestCsv("none.csv", "a,b\n"), "-o", output, "--where", "missing>0.5")).Exit.Should().NotBe(0);

        FileExists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("held.csv")]
    [InlineData("held.json")]
    public async Task A_report_needs_no_output_and_writes_no_file(string file)
    {
        var input = Table();
        if (file.EndsWith(".json", StringComparison.Ordinal))
        {
            (await RunSayingAsync("convert-format", "-i", input, "-o", GetTempPath(file), "--target", "JSON")).Exit.Should().Be(0);
            input = GetTempPath(file);
        }

        var before = Directory.GetFiles(Path.GetDirectoryName(input)!).Length;

        var (exit, said) = await RunSayingAsync("remove-constants", "-i", input, "--report-only", "--json");

        exit.Should().Be(0);
        var report = JsonDocument.Parse(said).RootElement.GetProperty("report");
        report.GetProperty("rows").GetInt32().Should().Be(4);
        report.GetProperty("inputColumnCount").GetInt32().Should().Be(5);
        var found = report.GetProperty("columns").EnumerateArray().Single();
        found.GetProperty("column").GetString().Should().Be("same");
        found.GetProperty("reason").GetString().Should().Be("constant");
        found.GetProperty("distinct").GetInt32().Should().Be(1);
        found.GetProperty("missing").GetDouble().Should().Be(0);

        (await RunSayingAsync("remove-constants", "-i", input, "-o", GetTempPath("copy.csv"), "--report-only")).Exit.Should().Be(0);
        Directory.GetFiles(Path.GetDirectoryName(input)!).Should().HaveCount(before);
    }

    [Fact]
    public async Task A_report_on_named_columns_says_why_each_was_found_and_which_names_were_not()
    {
        var (exit, said) = await RunSayingAsync("remove-columns", "-i", Table(), "-c", "id,nope", "--ignore-missing",
            "--where", "missing>=0.5,distinct>2", "--report-only", "--json");

        exit.Should().Be(0);
        var report = JsonDocument.Parse(said).RootElement.GetProperty("report");
        report.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("column").GetString() + ":" + c.GetProperty("reason").GetString())
            .Should().Equal("id:named", "gone:missing>=0.5 and distinct>2", "half:missing>=0.5 and distinct>2");
        JsonDocument.Parse(said).RootElement.GetProperty("namesNotInTheInput").EnumerateArray().Select(n => n.GetString()).Should().Equal("nope");
    }

    [Fact]
    public async Task The_json_is_the_whole_output_and_any_console_can_write_it()
    {
        Program.ShowsBanner(["remove-constants", "-i", "a.csv", "--report-only", "--json"]).Should().BeFalse();
        Program.ShowsBanner(["remove-constants", "-i", "a.csv", "--report-only"]).Should().BeTrue();

        var (_, said) = await RunSayingAsync("remove-constants", "-i", CreateTestCsv("name.csv", "열,b\nk,1\nk,2\n"), "--report-only", "--json");

        said.Should().MatchRegex(@"\A[\x00-\x7F]+\z");
        JsonDocument.Parse(said).RootElement.GetProperty("report").GetProperty("columns")[0].GetProperty("column").GetString().Should().Be("열");
    }

    [Theory]
    [InlineData("remove-constants")]
    [InlineData("remove-columns", "-c", "id")]
    [InlineData("remove-columns", "-o", "x.csv")]
    public async Task What_a_run_lacks_is_refused(string name, params string[] arguments) =>
        (await RunSayingAsync(name, ["-i", Table(), .. arguments])).Exit.Should().NotBe(0);

    [Fact]
    public void A_condition_is_written_as_it_is_read()
    {
        foreach (var text in new[] { "missing>0.5", "missing<=1", "distinct>=3", "distinct=1" })
            ColumnCondition.Parse(text).ToString().Should().Be(text);
    }
}
