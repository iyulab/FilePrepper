using System.CommandLine;

namespace FilePrepper.CLI.Commands;

/// <summary>
/// The options of a command that removes columns and can say which instead: <c>--report-only</c> writes no file and so needs no
/// <c>--output</c>.
/// </summary>
internal sealed class ColumnReportOptions
{
    public ColumnReportOptions(Command command, Option<string?> output)
    {
        command.Add(ReportOnly);
        command.Validators.Add(result =>
        {
            if (!result.GetValue(ReportOnly) && string.IsNullOrWhiteSpace(result.GetValue(output)))
                result.AddError("Option '--output' is required unless '--report-only' is given.");
        });
    }

    public Option<bool> ReportOnly { get; } = new("--report-only") { Description = "Say which columns would be removed and why, and write no file" };

    public static Option<string?> Output() =>
        new("--output", "-o") { Description = "Output file path (required unless --report-only)" };
}
