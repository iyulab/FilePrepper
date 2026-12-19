using FilePrepper.Utils;
using System.Globalization;
using FilePrepper.Pipeline;

namespace FilePrepper.Tasks.DateTimeOps;

/// <summary>
/// Rewrites a date column in another format, converts Excel serial numbers, or splits a date into numeric features;
/// see <see cref="DateTimeOption"/>.
/// </summary>
public class DateTimeTask : BaseTask<DateTimeOption>
{
    /// <summary>Creates the task.</summary>
    /// <param name="logger">Where progress is logged.</param>
    public DateTimeTask(ILogger<DateTimeTask> logger) : base(logger) { }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        _logger.LogInformation("Starting DateTime operation: {Mode}", Options.Mode);
        _logger.LogInformation("  Target column: {Column}", Options.Column);

        return Options.Mode switch
        {
            DateTimeMode.Parse => Rewrite(headers, value =>
                DateText.TryParseExact(value, Options.InputFormat!, out var date) ? DateText.Format(date, Options.OutputFormat) : null),
            DateTimeMode.ParseExcel => Rewrite(headers, FromExcel),
            DateTimeMode.ExtractFeatures => ExtractFeatures(headers),
            _ => throw new ArgumentException($"Unknown DateTime mode: {Options.Mode}")
        };
    }

    /// <summary>The column in the output format; a value that is no date stays as it is.</summary>
    private RowWork Rewrite(IReadOnlyList<string> headers, Func<string, string?> dateOf)
    {
        int successCount = 0, failCount = 0;
        return new RowWork(headers, record =>
        {
            if (record.TryGetValue(Options.Column, out var value) && !string.IsNullOrEmpty(value))
            {
                if (dateOf(value) is { } date)
                {
                    record[Options.Column] = date;
                    successCount++;
                }
                else
                {
                    _logger.LogWarning("Failed to parse DateTime value: {Value}", value);
                    failCount++;
                }
            }

            return record;
        }, () => _logger.LogInformation("✓ Parsed {SuccessCount} records ({FailCount} failed)", successCount, failCount));
    }

    private string? FromExcel(string value)
    {
        if (!NumberText.TryParse(value, out var serial))
            return null;

        try
        {
            // Excel dates: 1 = 1900-01-01, add days
            return DateText.Format(new DateTime(1899, 12, 30).AddDays(serial), Options.OutputFormat);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private RowWork ExtractFeatures(IReadOnlyList<string> headers)
    {
        var wanted = FeatureColumns(DateTimeOption.ParseFeatures(Options.Features))
            .Select(feature => (Column: $"{Options.Column}_{feature.Suffix}", feature.Value)).ToList();
        var output = headers.Union(wanted.Select(feature => feature.Column), StringComparer.Ordinal)
            .Where(column => !Options.RemoveOriginal || column != Options.Column).ToList();

        int successCount = 0, failCount = 0;
        return new RowWork(output, record =>
        {
            // Every row carries every feature column, empty where its date could not be read: the columns are the command's,
            // not those of whichever row happened to come first.
            foreach (var (column, _) in wanted)
                record[column] = string.Empty;

            if (record.TryGetValue(Options.Column, out var value) && !string.IsNullOrEmpty(value))
            {
                if (DateText.TryParse(value, out var date))
                {
                    foreach (var (column, valueOf) in wanted)
                        record[column] = valueOf(date);
                    successCount++;
                }
                else
                {
                    _logger.LogWarning("Failed to parse DateTime for feature extraction: {Value}", value);
                    failCount++;
                }
            }

            if (Options.RemoveOriginal)
                record.Remove(Options.Column);
            return record;
        }, () => _logger.LogInformation("✓ Extracted {FeatureCount} features from {SuccessCount} records ({FailCount} failed)",
            wanted.Count, successCount, failCount));
    }

    /// <summary>The columns each feature makes, in the order they are written, and how a date gives their value.</summary>
    private static List<(string Suffix, Func<DateTime, string> Value)> FeatureColumns(DateFeatures features)
    {
        var all = new (DateFeatures Flag, string Suffix, Func<DateTime, string> Value)[]
        {
            (DateFeatures.Year, "Year", date => date.Year.ToString()),
            (DateFeatures.Month, "Month", date => date.Month.ToString()),
            (DateFeatures.Day, "Day", date => date.Day.ToString()),
            (DateFeatures.Hour, "Hour", date => date.Hour.ToString()),
            (DateFeatures.Minute, "Minute", date => date.Minute.ToString()),
            (DateFeatures.DayOfWeek, "DayOfWeek", date => ((int)date.DayOfWeek).ToString()),
            (DateFeatures.DayOfYear, "DayOfYear", date => date.DayOfYear.ToString()),
            (DateFeatures.WeekOfYear, "WeekOfYear", date => DateText.WeekOfYear(date).ToString(CultureInfo.InvariantCulture)),
            (DateFeatures.Quarter, "Quarter", date => ((date.Month - 1) / 3 + 1).ToString()),
        };
        return [.. all.Where(feature => features.HasFlag(feature.Flag)).Select(feature => (feature.Suffix, feature.Value))];
    }

    protected override IEnumerable<string> GetRequiredColumns() => new[] { Options.Column };

    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        var errors = new List<string>();

        // Column existence will be validated by GetRequiredColumns
        // Additional mode-specific validation
        if (Options.Mode == DateTimeMode.Parse && string.IsNullOrWhiteSpace(Options.InputFormat))
        {
            errors.Add("InputFormat is required for Parse mode");
        }

        if (Options.Mode == DateTimeMode.ExtractFeatures && string.IsNullOrWhiteSpace(Options.Features))
        {
            errors.Add("Features are required for ExtractFeatures mode");
        }

        return errors.ToArray();
    }
}
