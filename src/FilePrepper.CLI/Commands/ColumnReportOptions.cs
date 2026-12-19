using System.CommandLine;
using System.Text.Json;
using FilePrepper.Tasks;
using Spectre.Console;

namespace FilePrepper.CLI.Commands;

/// <summary>
/// The options of a command that removes columns and can say which instead: <c>--report-only</c> writes no file and so needs no
/// <c>--output</c>, and <c>--json</c> gives the report to a program.
/// </summary>
internal sealed class ColumnReportOptions
{
    // The default encoder writes ASCII alone, so a column's name survives whatever code page the console has.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly Option<bool> _json = new("--json") { Description = "With --report-only: write the report as JSON" };

    public ColumnReportOptions(Command command, Option<string?> output)
    {
        command.Add(ReportOnly);
        command.Add(_json);
        command.Validators.Add(result =>
        {
            var reportOnly = result.GetValue(ReportOnly);
            if (!reportOnly && string.IsNullOrWhiteSpace(result.GetValue(output)))
                result.AddError("Option '--output' is required unless '--report-only' is given.");
            if (!reportOnly && result.GetValue(_json))
                result.AddError("Option '--json' writes the report of '--report-only', which is not given.");
        });
    }

    public Option<bool> ReportOnly { get; } = new("--report-only") { Description = "Say which columns would be removed and why, and write no file" };

    public static Option<string?> Output() =>
        new("--output", "-o") { Description = "Output file path (required unless --report-only)" };

    public bool WantsJson(ParseResult result) => result.GetValue(_json);

    /// <summary>Nothing else may be on the standard output: the names that matched no column, a warning otherwise, are in it.</summary>
    public static void WriteJson(ColumnReport report, IReadOnlyList<string> notInTheInput) =>
        AnsiConsole.Console.Profile.Out.Writer.WriteLine(JsonSerializer.Serialize(
            new { report.Rows, report.InputColumnCount, report.Columns, notInTheInput }, Json));
}
