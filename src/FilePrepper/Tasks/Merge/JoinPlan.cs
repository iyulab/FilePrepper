namespace FilePrepper.Tasks.Merge;

/// <summary>
/// The columns a join makes, settled from the two headers before any row is seen: every row gets the same ones, whether it has a
/// match or not, and a column of the right table whose name is taken gets a numbered name instead of writing over the left one.
/// </summary>
internal sealed class JoinPlan
{
    /// <summary>What joins the values of several key columns: it is not in a data cell, so ("a|b","c") and ("a","b|c") stay apart.</summary>
    private const char KeySeparator = '\u001F';

    private readonly string[] _leftKeys;
    private readonly string[] _rightKeys;
    private readonly (string Source, string Output)[] _left;
    private readonly (string Source, string Output)[] _right;

    private JoinPlan(string[] leftKeys, string[] rightKeys, (string, string)[] left, (string, string)[] right)
    {
        _leftKeys = leftKeys;
        _rightKeys = rightKeys;
        _left = left;
        _right = right;
        Headers = [.. _left.Concat(_right).Select(column => column.Output)];
    }

    /// <summary>The columns of the joined table, in order.</summary>
    public List<string> Headers { get; }

    /// <summary>
    /// Settles the columns from the two headers and the key columns as pairs; a key keeps the left column's name when no output
    /// name is given.
    /// </summary>
    public static JoinPlan Of(
        IReadOnlyList<string> leftHeaders, IReadOnlyList<string> rightHeaders, IReadOnlyList<JoinMapping> keys)
    {
        // A key renamed by an earlier file of the same merge goes by its new name from then on.
        var leftKeys = keys.Select(key =>
            key.LeftColumn.Name is { } name && !leftHeaders.Contains(name) && !string.IsNullOrEmpty(key.OutputColumnName)
                ? key.OutputColumnName
                : NameIn(leftHeaders, key.LeftColumn, "left")).ToArray();
        var rightKeys = keys.Select(key => NameIn(rightHeaders, key.RightColumn, "right")).ToArray();

        var left = leftHeaders.Select(header =>
        {
            var key = Array.IndexOf(leftKeys, header);
            return (header, key >= 0 && !string.IsNullOrEmpty(keys[key].OutputColumnName) ? keys[key].OutputColumnName! : header);
        }).ToArray();

        var taken = left.Select(column => column.Item2).ToHashSet(StringComparer.Ordinal);
        if (taken.Count != left.Length)
        {
            throw new ValidationException(
                "The output name of a join key is the name of another column of the left file.", ValidationExceptionErrorCode.General);
        }

        var others = rightHeaders.Where(header => !rightKeys.Contains(header)).ToArray();
        // A name of the right table that is free keeps it, so a numbered name is not one of those either.
        var kept = others.Where(header => !taken.Contains(header)).ToArray();
        var reserved = new HashSet<string>(taken.Concat(kept), StringComparer.Ordinal);
        var right = others.Select(header => (header, taken.Contains(header) ? NumberedName(header, reserved) : header)).ToArray();
        return new JoinPlan(leftKeys, rightKeys, left, right);
    }

    public string LeftKeyOf(Dictionary<string, string> row) => KeyOf(row, _leftKeys);

    public string RightKeyOf(Dictionary<string, string> row) => KeyOf(row, _rightKeys);

    /// <summary>A row of the joined table; a side with no row gives empty cells, and the key columns hold the side there is.</summary>
    public Dictionary<string, string> RowOf(Dictionary<string, string>? left, Dictionary<string, string>? right)
    {
        var row = new Dictionary<string, string>(_left.Length + _right.Length);
        foreach (var (source, output) in _left)
        {
            var key = left is null ? Array.IndexOf(_leftKeys, source) : -1;
            row[output] = key >= 0 ? CellOf(right, _rightKeys[key]) : CellOf(left, source);
        }

        foreach (var (source, output) in _right)
            row[output] = CellOf(right, source);
        return row;
    }

    private static string CellOf(Dictionary<string, string>? row, string column) =>
        row?.GetValueOrDefault(column, string.Empty) ?? string.Empty;

    private static string KeyOf(Dictionary<string, string> row, string[] columns) => columns.Length == 1
        ? CellOf(row, columns[0])
        : string.Join(KeySeparator, columns.Select(column => CellOf(row, column)));

    private static string NameIn(IReadOnlyList<string> headers, ColumnIdentifier column, string side)
    {
        if (column.Name is not null && headers.Contains(column.Name))
            return column.Name;
        if (column.Name is null && column.Index is { } index && index >= 0 && index < headers.Count)
            return headers[index];

        throw new ValidationException(
            $"Join key column '{column}' is not a column of the {side} file (columns: {string.Join(", ", headers)})",
            ValidationExceptionErrorCode.General);
    }

    private static string NumberedName(string name, HashSet<string> reserved)
    {
        var number = 2;
        while (!reserved.Add($"{name}_{number}"))
            number++;
        return $"{name}_{number}";
    }
}
