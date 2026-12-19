using FilePrepper.CLI.Commands;
using FilePrepper.Utils;
using AwesomeAssertions;

namespace FilePrepper.CLI.Tests;

/// <summary>
/// An option that takes a list of columns takes patterns (<c>*_delta</c>, <c>sensor_?</c>) beside names. A pattern that reaches no column is
/// refused like a name that is not there, and a command whose columns are not a plain list does not read one.
/// </summary>
public class ColumnPatternTests : CommandTestBase
{
    private static readonly string[] Header = ["id", "a_delta", "B_delta", "s1", "s2", "s10", "Smokes?", "x*"];

    [Theory]
    [InlineData("*_delta", "a_delta,B_delta")]
    [InlineData("s?", "s1,s2")]
    [InlineData("s*", "s1,s2,s10")]
    [InlineData("b_*", "")]
    [InlineData("_delta", "")]
    [InlineData("Smokes?", "Smokes?")]
    [InlineData(@"x\*", "x*")]
    [InlineData(@"\*", "")]
    [InlineData("*", "id,a_delta,B_delta,s1,s2,s10,Smokes?,x*")]
    public void A_pattern_names_whole_columns_with_case_and_a_name_names_itself(string entry, string columns) =>
        string.Join(',', ColumnSelector.Select([entry], Header)).Should().Be(columns);

    [Fact]
    public void Each_column_is_named_once_in_the_order_of_the_entries()
    {
        ColumnSelector.Select(["s2", "s*", "nope", "id"], Header).Should().Equal("s2", "s1", "s10", "id");
        ColumnSelector.Unmatched(["s2", "s*", "nope", "z*", "nope"], Header).Should().Equal("nope", "z*");
        new[] { "s*", "a?" }.Should().OnlyContain(e => ColumnSelector.IsPattern(e));
        new[] { "s", @"s\*", @"a\b" }.Should().OnlyContain(e => !ColumnSelector.IsPattern(e));
    }

    public static TheoryData<string, string[], string[]> Commands() => new()
    {
        { "remove-columns", ["--columns", "v*"], ["k", "w"] },
        { "reorder-columns", ["--order", "w,v*"], ["w", "v1", "v2", "k"] },
        { "normalize", ["--columns", "v*", "--method", "MinMax"], ["k", "v1", "v2", "w"] },
        { "stats", ["--columns", "v*", "--stats", "Mean"], ["k", "v1", "v2", "w", "v1_stat_Mean", "v2_stat_Mean"] },
        { "clean", ["--columns", "v*"], ["k", "v1", "v2", "w"] },
        { "drop-duplicates", ["--subset-only", "--columns", "v*"], ["k", "v1", "v2", "w"] },
        { "one-hot-encoding", ["--columns", "v*"], ["k", "w", "v1_1", "v1_3", "v2_2", "v2_4"] },
        { "window", ["--type", "rolling", "--method", "mean", "--window-size", "2", "--columns", "v*"], ["k", "v1", "v2", "w", "v1_rolling", "v2_rolling"] },
    };

    [Theory]
    [MemberData(nameof(Commands))]
    public async Task Every_command_with_a_list_of_columns_takes_a_pattern_and_refuses_one_that_reaches_none(string name, string[] arguments, string[] header)
    {
        var input = CreateTestCsv("in.csv", ["k", "v1", "v2", "w"], [["a", "1", "2", "5"], ["b", "3", "4", "6"], ["c", "1", "2", "7"]]);
        var output = GetTempPath("out.csv");
        var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == name);

        (await RunCommandAsync(command, ["--input", input, "--output", output, .. arguments])).Should().Be(0);
        var (written, rows) = ReadCsvWithHeaders(output);
        written.Should().Equal(header);
        rows.Should().HaveCount(name == "drop-duplicates" ? 2 : 3);

        File.Delete(output);
        var reachingNone = arguments.Select(a => a.Replace("v*", "q*", StringComparison.Ordinal)).ToArray();
        (await RunCommandAsync(command, ["--input", input, "--output", output, .. reachingNone])).Should().NotBe(0);
        FileExists(output).Should().BeFalse();
    }

    [Fact]
    public async Task A_command_that_does_not_take_patterns_refuses_one_instead_of_doing_nothing()
    {
        var input = CreateTestCsv("in.csv", ["v1", "v2"], [["1", "2"]]);
        var output = GetTempPath("out.csv");
        var replace = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == "replace");

        (await RunCommandAsync(replace, "--input", input, "--output", output, "--replacements", "v*:1=9")).Should().NotBe(0);
        FileExists(output).Should().BeFalse();
    }
}
