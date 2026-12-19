using Microsoft.Extensions.Logging;
using System.Globalization;

namespace FilePrepper.Tasks.CSVCleaner;

/// <summary>
/// Task to clean CSV numeric data by removing thousand separators
/// </summary>
public class CSVCleanerTask : BaseTask<CSVCleanerOption>
{
    public CSVCleanerTask(ILogger<CSVCleanerTask> logger) : base(logger)
    {
    }

    protected override IEnumerable<string> GetRequiredColumns() => Options.TargetColumns;

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var columnsToClean = (Options.TargetColumns.Count > 0 ? ColumnsNamed(Options.TargetColumns) : headers).ToHashSet();
        _logger.LogInformation("Cleaning {Count} column(s)", columnsToClean.Count);

        long totalCleaned = 0;
        return new RowWork(
            headers,
            record =>
            {
                foreach (var column in headers)
                {
                    var value = record.GetValueOrDefault(column, string.Empty);

                    // Strip carriage return applies to all columns
                    if (Options.StripCarriageReturn && value.Contains('\r'))
                    {
                        value = value.Replace("\r", "");
                        totalCleaned++;
                    }

                    if (columnsToClean.Contains(column))
                    {
                        var cleaned = CleanNumericValue(value, out var wasCleaned, out var hasError);
                        if (wasCleaned)
                            totalCleaned++;
                        if (hasError && !Options.IgnoreErrors)
                        {
                            throw new InvalidOperationException(
                                $"Invalid numeric value '{value}' in column '{column}' after cleaning");
                        }

                        value = cleaned;
                    }

                    record[column] = value;
                }

                return record;
            },
            () => _logger.LogInformation("Cleaning completed: {Cleaned} values cleaned", totalCleaned));
    }

    private string CleanNumericValue(string value, out bool wasCleaned, out bool hasError)
    {
        wasCleaned = false;
        hasError = false;

        if (string.IsNullOrWhiteSpace(value))
            return value;

        var originalValue = value;
        var cleaned = value;

        // Remove thousand separators
        if (cleaned.Contains(Options.ThousandSeparator))
        {
            cleaned = cleaned.Replace(Options.ThousandSeparator.ToString(), "");
            wasCleaned = true;
        }

        // Remove whitespace if requested
        if (Options.RemoveWhitespace && cleaned.Contains(' '))
        {
            cleaned = cleaned.Replace(" ", "");
            wasCleaned = true;
        }

        // Validate if requested
        if (Options.ValidateNumeric && wasCleaned)
        {
            // Try to parse as double to validate
            if (!double.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
            {
                hasError = true;
                _logger.LogWarning("Value '{Original}' cleaned to '{Cleaned}' is not a valid number",
                    originalValue, cleaned);
            }
        }

        return cleaned;
    }
}
