using System.CommandLine;
using FilePrepper.Tasks;
using FilePrepper.Tasks.RemoveColumns;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Console;

namespace FilePrepper.CLI.Commands;

public class RemoveColumnsCommand : BaseCommand
{
    private readonly Option<string> _inputOption;
    private readonly Option<string?> _outputOption;
    private readonly Option<string[]?> _columnsOption;
    private readonly Option<string[]?> _whereOption;
    private readonly ColumnReportOptions _report;
    private readonly Option<bool> _ignoreMissingOption = new Option<bool>("--ignore-missing") { Description = "Skip a name that is not a column of the input, with a warning, instead of failing" };

    public RemoveColumnsCommand(ILoggerFactory loggerFactory)
        : base("remove-columns", "Remove specified columns from the input file", loggerFactory)
    {
        _inputOption = new Option<string>("--input", new[] { "-i" }) { Description = "Input file path", Required = true };
        _outputOption = ColumnReportOptions.Output();
        _columnsOption = new Option<string[]?>("--columns", new[] { "-c" }) { Description = "Columns to remove, by name or pattern (*_delta); required unless --where is given", CustomParser = result => ListOption.Split(result) };
        _whereOption = new Option<string[]?>("--where") { Description = "Remove the columns that meet every condition on what they hold: missing (share of empty cells) or distinct (number of values), e.g. missing>0.5", CustomParser = result => ListOption.Split(result) };

        Add(_inputOption);
        Add(_outputOption);
        Add(_columnsOption);
        Add(_whereOption);
        Add(_ignoreMissingOption);
        _report = new ColumnReportOptions(this, _outputOption);
        Validators.Add(result =>
        {
            if (result.GetValue(_columnsOption) is not { Length: > 0 } && result.GetValue(_whereOption) is not { Length: > 0 })
                result.AddError("Give '--columns', '--where' or both: nothing says which columns to remove.");
        });

        this.SetAction(async (parseResult) =>
        {
            var encoding = parseResult.GetValue(CommonOptions.Encoding) ?? "auto";
            var skipRows = parseResult.GetValue(CommonOptions.SkipRows);

            return await ExecuteAsync(
                parseResult.GetValue(_inputOption)!,
                parseResult.GetValue(_outputOption) ?? string.Empty,
                parseResult.GetValue(_columnsOption) ?? [],
                parseResult.GetValue(_whereOption) ?? [],
                parseResult.GetValue(_report.ReportOnly),
                _report.WantsJson(parseResult),
                parseResult.GetValue(_ignoreMissingOption),
                parseResult.GetValue(CommonOptions.HasHeader),
                parseResult.GetValue(CommonOptions.IgnoreErrors),
                parseResult.GetValue(CommonOptions.Verbose),
                encoding,
                skipRows);
        });
    }

    private async Task<int> ExecuteAsync(string inputPath, string outputPath, string[] columns, string[] where, bool reportOnly, bool json, bool ignoreMissing,
        bool hasHeader, bool ignoreErrors, bool verbose, string encoding, int skipRows)
    {
        try
        {
            var options = new RemoveColumnsOption
            {
                InputPath = inputPath,
                IgnoreMissingColumns = ignoreMissing,
                OutputPath = outputPath,
                RemoveColumns = columns.ToList(),
                Where = [.. where],
                ReportOnly = reportOnly,
                HasHeader = hasHeader,
                IgnoreErrors = ignoreErrors,
                Encoding = encoding,
                SkipRows = skipRows
            };

            if (json)
            {
                var reporting = new RemoveColumnsTask(NullLogger<RemoveColumnsTask>.Instance);
                if (!await reporting.ExecuteAsync(new TaskContext(options)))
                {
                    DisplayError("Failed to find the columns");
                    return ExitCodes.Error;
                }

                ColumnReportOptions.WriteJson(reporting.Report!, reporting.NamedColumns!.NotInTheInput);
                return ExitCodes.Success;
            }

            return await RunWithStatusAsync("Removing columns...", async ctx =>
                {
                    var taskLogger = LoggerFactory.CreateLogger<RemoveColumnsTask>();
                    var task = new RemoveColumnsTask(taskLogger);
                    var taskContext = new TaskContext(options);

                    var success = await task.ExecuteAsync(taskContext);
                    if (success && reportOnly)
                    {
                        // The report is what this run is for, so --quiet (which turns off the commentary) does not turn it off.
                        var found = task.Report!.Columns;
                        AnsiConsole.MarkupLine(found.Count == 0
                            ? "No column to remove."
                            : $"Columns to remove ({found.Count} of {task.Report.InputColumnCount}): {Markup.Escape(string.Join(", ", found.Select(column => $"{column.Column} ({column.Reason})")))}");
                        return ExitCodes.Success;
                    }

                    if (success)
                    {
                        DisplaySuccess(task.NamedColumns!.Summary("Columns removed", left: true, outputPath));
                        return ExitCodes.Success;
                    }

                    DisplayError("Failed to remove columns");
                    return ExitCodes.Error;
                });
        }
        catch (Exception ex)
        {
            return HandleError(ex);
        }
    }
}
