using Microsoft.Extensions.Logging;

namespace FilePrepper.Tasks.StringOps;

/// <summary>Applies one text operation — substring, concat, replace, trim, upper or lower — to a column of every record; see <see cref="StringOption"/>.</summary>
public class StringTask : BaseTask<StringOption>
{
    /// <summary>Creates the task.</summary>
    /// <param name="logger">Where progress is logged.</param>
    public StringTask(ILogger<StringTask> logger) : base(logger) { }

    protected override IEnumerable<string> GetRequiredColumns() =>
        Options.Mode == StringMode.Concat
            ? (Options.Columns ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [Options.Column];

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        _logger.LogInformation("String operation: {Mode}", Options.Mode);
        var (output, make) = Operation();
        return new RowWork(headers.Contains(output) ? headers : [.. headers, output], record =>
        {
            record[output] = make(record);
            return record;
        });
    }

    /// <summary>The column the operation writes and the value it gives a row.</summary>
    private (string Output, Func<Dictionary<string, string>, string> Make) Operation()
    {
        var source = Options.Column;
        var output = Options.OutputColumn ?? source;
        string Value(Dictionary<string, string> record) => record.GetValueOrDefault(source, string.Empty);
        switch (Options.Mode)
        {
            case StringMode.Substring:
                return (Options.OutputColumn ?? $"{source}_substring", record => Substring(Value(record), Options.StartIndex, Options.Length));
            case StringMode.Concat:
                var columns = Options.Columns!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return (Options.OutputColumn!, record =>
                    string.Join(Options.Separator, columns.Select(column => record.GetValueOrDefault(column, string.Empty))));
            case StringMode.Replace:
                return (output, record => Value(record).Replace(Options.OldValue!, Options.NewValue ?? ""));
            case StringMode.Trim:
                return (output, record => Options.TrimMode switch
                {
                    TrimMode.Both => Value(record).Trim(),
                    TrimMode.Start => Value(record).TrimStart(),
                    TrimMode.End => Value(record).TrimEnd(),
                    _ => Value(record)
                });
            case StringMode.Upper:
                return (output, record => Value(record).ToUpperInvariant());
            case StringMode.Lower:
                return (output, record => Value(record).ToLowerInvariant());
            default:
                throw new ArgumentException($"Unknown string mode: {Options.Mode}");
        }
    }

    /// <summary>What there is of the part asked for; nothing when it starts outside the text or its length is negative.</summary>
    private static string Substring(string value, int start, int? length) =>
        start < 0 || start >= value.Length || length < 0
            ? string.Empty
            : value.Substring(start, Math.Min(length ?? int.MaxValue, value.Length - start));
}
