using System.CommandLine;
using FilePrepper.Tasks;
using FilePrepper.Tasks.RemoveColumns;
using Microsoft.Extensions.Logging;
using Spectre.Console;

namespace FilePrepper.CLI.Commands;

public class RemoveColumnsCommand : BaseCommand
{
    private readonly Option<string> _inputOption;
    private readonly Option<string> _outputOption;
    private readonly Option<string[]> _columnsOption;
    private readonly Option<bool> _ignoreMissingOption = new Option<bool>("--ignore-missing") { Description = "Skip a name that is not a column of the input, with a warning, instead of failing" };

    public RemoveColumnsCommand(ILoggerFactory loggerFactory)
        : base("remove-columns", "Remove specified columns from the input file", loggerFactory)
    {
        _inputOption = new Option<string>("--input", new[] { "-i" }) { Description = "Input file path", Required = true };
        _outputOption = new Option<string>("--output", new[] { "-o" }) { Description = "Output file path", Required = true };
        _columnsOption = new Option<string[]>("--columns", new[] { "-c" }) { Description = "Columns to remove, by name or pattern (*_delta)", CustomParser = result => ListOption.Split(result), Required = true };

        Add(_inputOption);
        Add(_outputOption);
        Add(_columnsOption);
        Add(_ignoreMissingOption);

        this.SetAction(async (parseResult) =>
        {
            var encoding = parseResult.GetValue(CommonOptions.Encoding) ?? "auto";
            var skipRows = parseResult.GetValue(CommonOptions.SkipRows);

            return await ExecuteAsync(
                parseResult.GetValue(_inputOption)!,
                parseResult.GetValue(_outputOption)!,
                parseResult.GetValue(_columnsOption)!,
                parseResult.GetValue(_ignoreMissingOption),
                parseResult.GetValue(CommonOptions.HasHeader),
                parseResult.GetValue(CommonOptions.IgnoreErrors),
                parseResult.GetValue(CommonOptions.Verbose),
                encoding,
                skipRows);
        });
    }

    private async Task<int> ExecuteAsync(string inputPath, string outputPath, string[] columns, bool ignoreMissing,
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
                HasHeader = hasHeader,
                IgnoreErrors = ignoreErrors,
                Encoding = encoding,
                SkipRows = skipRows
            };

            return await RunWithStatusAsync("Removing columns...", async ctx =>
                {
                    var taskLogger = LoggerFactory.CreateLogger<RemoveColumnsTask>();
                    var task = new RemoveColumnsTask(taskLogger);
                    var taskContext = new TaskContext(options);

                    var success = await task.ExecuteAsync(taskContext);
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
