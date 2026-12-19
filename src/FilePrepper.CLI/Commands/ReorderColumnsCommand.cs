using System.CommandLine;
using FilePrepper.Tasks;
using FilePrepper.Tasks.ReorderColumns;
using Microsoft.Extensions.Logging;
using Spectre.Console;

namespace FilePrepper.CLI.Commands;

public class ReorderColumnsCommand : BaseCommand
{
    private readonly Option<string> _inputOption;
    private readonly Option<string> _outputOption;
    private readonly Option<string[]> _orderOption;
    private readonly Option<bool> _ignoreMissingOption = new Option<bool>("--ignore-missing") { Description = "Skip a name that is not a column of the input, with a warning, instead of failing" };

    public ReorderColumnsCommand(ILoggerFactory loggerFactory)
        : base("reorder-columns", "Reorder columns in the specified order", loggerFactory)
    {
        _inputOption = new Option<string>("--input", new[] { "-i" }) { Description = "Input file path", Required = true };
        _outputOption = new Option<string>("--output", new[] { "-o" }) { Description = "Output file path", Required = true };
        _orderOption = new Option<string[]>("--order") { Description = "Desired column order, by name or pattern (*_delta)", CustomParser = result => ListOption.Split(result), Required = true };

        Add(_inputOption);
        Add(_outputOption);
        Add(_orderOption);
        Add(_ignoreMissingOption);

        this.SetAction(async (parseResult) =>
        {
            var encoding = parseResult.GetValue(CommonOptions.Encoding) ?? "auto";
            var skipRows = parseResult.GetValue(CommonOptions.SkipRows);

            return await ExecuteAsync(
                parseResult.GetValue(_inputOption)!,
                parseResult.GetValue(_outputOption)!,
                parseResult.GetValue(_orderOption)!,
                parseResult.GetValue(_ignoreMissingOption),
                parseResult.GetValue(CommonOptions.HasHeader),
                parseResult.GetValue(CommonOptions.IgnoreErrors),
                parseResult.GetValue(CommonOptions.Verbose),
                encoding,
                skipRows);
        });
    }

    private async Task<int> ExecuteAsync(string inputPath, string outputPath, string[] order, bool ignoreMissing,
        bool hasHeader, bool ignoreErrors, bool verbose, string encoding, int skipRows)
    {
        try
        {
            var options = new ReorderColumnsOption
            {
                InputPath = inputPath,
                IgnoreMissingColumns = ignoreMissing,
                OutputPath = outputPath,
                Order = order.ToList(),
                HasHeader = hasHeader,
                IgnoreErrors = ignoreErrors,
                Encoding = encoding,
                SkipRows = skipRows
            };

            return await RunWithStatusAsync("Reordering columns...", async ctx =>
                {
                    var taskLogger = LoggerFactory.CreateLogger<ReorderColumnsTask>();
                    var task = new ReorderColumnsTask(taskLogger);
                    var taskContext = new TaskContext(options);

                    var success = await task.ExecuteAsync(taskContext);
                    if (success)
                    {
                        DisplaySuccess(task.NamedColumns!.Summary("Columns placed first", left: false, outputPath));
                        return ExitCodes.Success;
                    }

                    DisplayError("Failed to reorder columns");
                    return ExitCodes.Error;
                });
        }
        catch (Exception ex)
        {
            return HandleError(ex);
        }
    }
}
