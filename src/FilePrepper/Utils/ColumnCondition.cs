using System.Diagnostics.CodeAnalysis;

namespace FilePrepper.Utils;

/// <summary>
/// A condition on what a column holds, written <c>missing&gt;0.5</c> (the share of the rows with an empty cell, from 0 to 1) or
/// <c>distinct&lt;=1</c> (how many different texts, an empty cell being one), with <c>&gt;</c>, <c>&gt;=</c>, <c>&lt;</c>, <c>&lt;=</c> or <c>=</c>.
/// </summary>
public sealed record ColumnCondition
{
    private static readonly string[] Operators = [">=", "<=", ">", "<", "="];

    private readonly bool _onDistinct;
    private readonly string _operator;
    private readonly double _value;

    private ColumnCondition(bool onDistinct, string @operator, double value)
    {
        _onDistinct = onDistinct;
        _operator = @operator;
        _value = value;
    }

    /// <summary>How many different texts must be counted before the condition is settled whatever else a column holds.</summary>
    internal int DistinctNeeded => _onDistinct ? (int)Math.Min(int.MaxValue, Math.Floor(_value) + 1) : 0;

    /// <summary>Whether the column is one the condition speaks of.</summary>
    public bool Holds(ColumnFacts column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var actual = _onDistinct ? column.Distinct : column.Missing;
        return _operator switch
        {
            ">=" => actual >= _value,
            "<=" => actual <= _value,
            ">" => actual > _value,
            "<" => actual < _value,
            _ => actual == _value,
        };
    }

    /// <summary>Reads a condition; when it cannot be read, <paramref name="error"/> says what is wrong with it.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ColumnCondition? condition, [NotNullWhen(false)] out string? error)
    {
        condition = null;
        var written = text?.Trim() ?? string.Empty;
        var at = written.IndexOfAny(['<', '>', '=']);
        var property = at < 0 ? written : written[..at].TrimEnd();
        if (at < 0 || property is not ("missing" or "distinct"))
        {
            error = $"'{written}' is not a condition on a column: write missing>0.5 or distinct<=1 (quoted, as < and > mean something to a shell)";
            return false;
        }

        var sign = Operators.First(o => written.AsSpan(at).StartsWith(o, StringComparison.Ordinal));
        var number = written[(at + sign.Length)..].Trim();
        if (!NumberText.TryParse(number, out var value) || value < 0 || (property == "missing" && value > 1))
        {
            error = property == "missing"
                ? $"'{written}': missing is compared with a share of the rows from 0 to 1 (half is 0.5), not '{number}'"
                : $"'{written}': distinct is compared with a count, not '{number}'";
            return false;
        }

        error = null;
        condition = new ColumnCondition(property == "distinct", sign, value);
        return true;
    }

    /// <summary>Reads a condition.</summary>
    /// <exception cref="ArgumentException">It cannot be read.</exception>
    public static ColumnCondition Parse(string text) =>
        TryParse(text, out var condition, out var error) ? condition : throw new ArgumentException(error, nameof(text));

    /// <inheritdoc/>
    public override string ToString() => $"{(_onDistinct ? "distinct" : "missing")}{_operator}{NumberText.Format(_value)}";
}
