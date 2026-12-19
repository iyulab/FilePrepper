using System.CommandLine;
using FilePrepper.Tasks;
using FilePrepper.Tasks.RemoveConstants;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Console;

namespace FilePrepper.CLI.Commands;

public class RemoveConstantsCommand : BaseCommand
{
    private readonly Option<string> _inputOption;
    private readonly Option<string?> _outputOption;
    private readonly Option<double> _thresholdOption;
    private readonly ColumnReportOptions _report;

    public RemoveConstantsCommand(ILoggerFactory loggerFactory)
        : base("remove-constants", "Remove constant or low-variety columns from the input file", loggerFactory)
    {
        _inputOption = new Option<string>("--input", new[] { "-i" }) { Description = "Input file path", Required = true };
        _outputOption = ColumnReportOptions.Output();
        _thresholdOption = new Option<double>("--threshold", new[] { "-t" })
        {
            Description = "Remove columns whose distinct values / rows is at or below this (0.0 = exact constants only, 0.01 = at most 1% distinct values)",
            DefaultValueFactory = _ => 0.0
        };

        Add(_inputOption);
        Add(_outputOption);
        Add(_thresholdOption);
        _report = new ColumnReportOptions(this, _outputOption);

        this.SetAction(async (parseResult) =>
        {
            var encoding = parseResult.GetValue(CommonOptions.Encoding) ?? "auto";
            var skipRows = parseResult.GetValue(CommonOptions.SkipRows);

            return await ExecuteAsync(
                parseResult.GetValue(_inputOption)!,
                parseResult.GetValue(_outputOption) ?? string.Empty,
                parseResult.GetValue(_thresholdOption),
                parseResult.GetValue(_report.ReportOnly),
                _report.WantsJson(parseResult),
                parseResult.GetValue(CommonOptions.HasHeader),
                parseResult.GetValue(CommonOptions.IgnoreErrors),
                parseResult.GetValue(CommonOptions.Verbose),
                encoding,
                skipRows);
        });
    }

    private async Task<int> ExecuteAsync(string inputPath, string outputPath, double threshold,
        bool reportOnly, bool json, bool hasHeader, bool ignoreErrors, bool verbose, string encoding, int skipRows)
    {
        try
        {
            var options = new RemoveConstantsOption
            {
                InputPath = inputPath,
                OutputPath = outputPath,
                UniqueRatioThreshold = threshold,
                ReportOnly = reportOnly,
                HasHeader = hasHeader,
                IgnoreErrors = ignoreErrors,
                Encoding = encoding,
                SkipRows = skipRows
            };

            if (json)
            {
                var reporting = new RemoveConstantsTask(NullLogger<RemoveConstantsTask>.Instance);
                if (!await reporting.ExecuteAsync(new TaskContext(options)))
                {
                    DisplayError("Failed to analyze the columns");
                    return ExitCodes.Error;
                }

                ColumnReportOptions.WriteJson(reporting.Report!, []);
                return ExitCodes.Success;
            }

            return await RunWithStatusAsync("Analyzing columns...", async ctx =>
                {
                    var taskLogger = LoggerFactory.CreateLogger<RemoveConstantsTask>();
                    var task = new RemoveConstantsTask(taskLogger);
                    var taskContext = new TaskContext(options);

                    var success = await task.ExecuteAsync(taskContext);
                    if (success)
                    {
                        var found = task.FoundColumns;
                        if (reportOnly)
                        {
                            // The report is what this run is for, so --quiet (which turns off the commentary) does not turn it off.
                            AnsiConsole.MarkupLine(found.Count == 0
                                ? "No constant or low-variety columns."
                                : $"Constant or low-variety columns ({found.Count}): {Markup.Escape(string.Join(", ", found))}");
                            DisplaySuccess("Column analysis complete (report-only mode)");
                        }
                        else
                        {
                            DisplaySuccess(found.Count == 0
                                ? $"No constant columns to remove: {outputPath}"
                                : $"Constant columns removed ({found.Count}: {string.Join(", ", found)}): {outputPath}");
                        }
                        return ExitCodes.Success;
                    }

                    DisplayError("Failed to remove constant columns");
                    return ExitCodes.Error;
                });
        }
        catch (Exception ex)
        {
            return HandleError(ex);
        }
    }
}
