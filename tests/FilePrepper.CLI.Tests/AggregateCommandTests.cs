using FilePrepper.CLI.Commands;
using AwesomeAssertions;

namespace FilePrepper.CLI.Tests;

/// <summary>
/// Several aggregates can be given in each form the help names — one comma-separated value, values separated by spaces, or
/// <c>-a</c> repeated — and each gives the same table. The space form was refused ("Unrecognized command or argument"), and the help
/// named no form at all.
/// </summary>
public class AggregateCommandTests : CommandTestBase
{
    private async Task<string> AnswerAsync(string tag, params string[] aggregates)
    {
        var input = GetTempPath($"aggregate-{tag}-in.csv");
        await File.WriteAllTextAsync(input, "g,v\na,1\na,3\nb,\n");
        var output = GetTempPath($"aggregate-{tag}-out.csv");
        var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == "aggregate");

        var exit = await RunCommandAsync(command, ["--input", input, "--output", output, "--group-by", "g", .. aggregates]);

        exit.Should().Be(0);
        return (await File.ReadAllTextAsync(output)).ReplaceLineEndings("\n");
    }

    [Fact]
    public async Task Several_aggregates_give_one_table_in_each_form_of_the_option()
    {
        const string expected = "g,top,n\na,3,2\nb,,0\n";

        (await AnswerAsync("comma", "-a", "v:Max:top,v:Count:n")).Should().Be(expected);
        (await AnswerAsync("space", "-a", "v:Max:top", "v:Count:n")).Should().Be(expected);
        (await AnswerAsync("repeat", "-a", "v:Max:top", "-a", "v:Count:n")).Should().Be(expected);
    }

    [Fact]
    public async Task The_command_takes_the_functions_of_a_window_and_average_as_the_mean()
    {
        (await AnswerAsync("names", "-a", "v:average:m,v:median:mid,v:last:l")).Should().Be("g,m,mid,l\na,2,2,3\nb,,,\n");
    }

    [Fact]
    public async Task Order_by_says_which_row_is_the_last()
    {
        var input = GetTempPath("aggregate-order-in.csv");
        await File.WriteAllTextAsync(input, "g,day,status\na,2026-03-01,closed\na,2026-01-01,open\n");
        var output = GetTempPath("aggregate-order-out.csv");
        var command = CommandFactory.CreateAllCommands(LoggerFactory).Single(c => c.Name == "aggregate");

        var exit = await RunCommandAsync(command, ["--input", input, "--output", output, "--group-by", "g", "-a", "status:Last:latest", "--order-by", "day"]);

        exit.Should().Be(0);
        (await File.ReadAllTextAsync(output)).ReplaceLineEndings("\n").Should().Be("g,latest\na,closed\n");
    }
}
