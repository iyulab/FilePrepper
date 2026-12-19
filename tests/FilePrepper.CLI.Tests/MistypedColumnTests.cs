using System.Text.RegularExpressions;
using FilePrepper.CLI.Commands;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Spectre.Console;

namespace FilePrepper.CLI.Tests;

/// <summary>
/// A column name that is not in the file is an error, from the command line, for every command that acts on a column. Thirteen
/// commands used to succeed on a mistyped column having done nothing to it: <c>BaseTask.GetRequiredColumns</c> was overridden by
/// nine tasks and called by none. The three commands that apply a list of names (<c>remove-columns</c>, <c>rename-columns</c>,
/// <c>reorder-columns</c>) refuse one too; with <c>--ignore-missing</c> (one list serving files that differ) they skip it and warn.
/// </summary>
public class MistypedColumnTests : CommandTestBase
{
    private static readonly string[] ColumnNamesOfTheSmokeFile = ["Price", "Quantity", "Name", "Category", "Const", "OrderDate", "Tags", "Sizes", "Id", "Amount"];

    /// <summary>Commands that skip a name that is not a column, with a warning, when given <c>--ignore-missing</c>.</summary>
    private static readonly string[] Tolerant = ["remove-columns", "rename-columns", "reorder-columns"];

    /// <summary>Commands whose invocation names no existing column (they add one, or work on the whole file).</summary>
    private static readonly string[] NamingNoExistingColumn = ["add-columns", "convert-format", "data-sampling", "merge", "remove-constants"];

    private static readonly Regex AnyOfThem = new(@"\b(" + string.Join("|", ColumnNamesOfTheSmokeFile) + @")\b", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static string[] Mistype(IEnumerable<string> arguments) => [.. arguments.Select(argument => AnyOfThem.Replace(argument, "Nope"))];

    public static TheoryData<string> CommandNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in EveryCommandRunsTests.Cases.Keys.Order(StringComparer.Ordinal)) data.Add(name);
        return data;
    }

    [Theory]
    [MemberData(nameof(CommandNames))]
    public async Task A_column_that_is_not_in_the_file_is_refused_unless_skipping_is_asked_for(string name)
    {
        var arguments = EveryCommandRunsTests.Cases[name];
        var mistyped = Mistype(arguments);
        if (NamingNoExistingColumn.Contains(name))
        {
            mistyped.Should().Equal(arguments, "this command's invocation names no existing column");
            return;
        }

        mistyped.Should().NotEqual(arguments, "the case must name a column to mistype");
        var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == name);
        var input = CreateTestCsv("smoke.csv", EveryCommandRunsTests.Data);
        var output = GetTempPath(name + ".csv");
        var inputs = name == "merge-asof" ? [input, CreateTestCsv("right.csv", EveryCommandRunsTests.Right)] : new[] { input };

        var exit = await RunCommandAsync(command, ["--input", .. inputs, "--output", output, .. mistyped]);

        exit.Should().NotBe(0);
        FileExists(output).Should().BeFalse();

        if (Tolerant.Contains(name))
        {
            var skipping = await RunCommandAsync(command, ["--input", .. inputs, "--output", output, .. mistyped, "--ignore-missing"]);
            skipping.Should().Be(0);
            FileExists(output).Should().BeTrue();
        }
    }

    [Fact]
    public async Task Remove_columns_says_how_many_columns_went_and_how_many_names_matched_none()
    {
        var input = CreateTestCsv("five.csv", ["id", "a_first", "a_delta", "b_delta", "c"], [["1", "2", "3", "4", "5"]]);
        var output = GetTempPath("out.csv");
        var task = new FilePrepper.Tasks.RemoveColumns.RemoveColumnsTask(LoggerFactory.CreateLogger<FilePrepper.Tasks.RemoveColumns.RemoveColumnsTask>());
        var options = new FilePrepper.Tasks.RemoveColumns.RemoveColumnsOption
        {
            InputPath = input,
            OutputPath = output,
            HasHeader = true,
            RemoveColumns = ["a_delta", "Nope", "b_delta", "x_delta", "a_delta"],
            IgnoreMissingColumns = true,
        };

        (await task.ExecuteAsync(new FilePrepper.Tasks.TaskContext(options))).Should().BeTrue();

        task.NamedColumns!.Matched.Should().Equal("a_delta", "b_delta");
        task.NamedColumns.NotInTheInput.Should().Equal("Nope", "x_delta");
        task.NamedColumns.Summary("Columns removed", left: true, "out.csv")
            .Should().Be("Columns removed: 2 of 5, 3 left; 2 names are not columns of the input: out.csv");
    }

    [Theory]
    [InlineData("rename-columns", "-m", "a:A", "-m", "Nope:N --ignore-missing", "Columns renamed: 1 of 3; 1 name is not a column of the input")]
    [InlineData("reorder-columns", "--order", "c,Nope,a", "--ignore-missing", null, "Columns placed first: 2 of 3; 1 name is not a column of the input")]
    [InlineData("remove-columns", "-c", "b", null, null, "Columns removed: 1 of 3, 2 left")]
    public async Task Each_tolerant_command_says_how_many_columns_its_names_reached(
        string command, string option, string value, string? option2, string? value2, string expected)
    {
        var input = CreateTestCsv("three.csv", ["a", "b", "c"], [["1", "2", "3"]]);
        var output = GetTempPath("out.csv");
        string[] args = [command, "-i", input, "-o", output, option, value, .. new[] { option2, value2 }.OfType<string>().SelectMany(a => a.Split(' '))];

        var said = new StringWriter();
        var previous = AnsiConsole.Console;
        int exit;
        try
        {
            AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Out = new AnsiConsoleOutput(said),
                Ansi = AnsiSupport.No,
                Interactive = InteractionSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
            });
            exit = await RunCommandAsync(CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == command), args[1..]);
        }
        finally
        {
            AnsiConsole.Console = previous;
        }

        exit.Should().Be(0);
        Regex.Replace(said.ToString(), @"\s+", " ").Should().Contain(expected);
    }

    [Fact]
    public void The_sweep_sees_the_commands_it_polices()
    {
        // Every command is either swept, tolerant by design, or listed as naming no existing column.
        EveryCommandRunsTests.Cases.Keys.Count(name => !NamingNoExistingColumn.Contains(name)).Should().BeGreaterThan(20);
        Tolerant.Concat(NamingNoExistingColumn).Should().OnlyContain(name => EveryCommandRunsTests.Cases.ContainsKey(name));
        Mistype(["--columns", "Price,Quantity"]).Should().Equal("--columns", "Nope,Nope");
        Mistype(["--mode", "upper"]).Should().Equal("--mode", "upper");
    }
}
