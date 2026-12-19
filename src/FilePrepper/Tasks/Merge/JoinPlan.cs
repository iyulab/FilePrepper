namespace FilePrepper.Tasks.Merge;

/// <summary>
/// The columns a join makes, settled from the two headers before any row is seen: every row gets the same ones, whether it has a
/// match or not, and a column of the right table whose name is taken gets a numbered name instead of writing over the left one.
/// Rows are cells in the order of their header.
/// </summary>
internal sealed class JoinPlan
{
    private readonly int[] _leftKeys;
    private readonly int[] _rightKeys;
    private readonly int _leftCount;

    /// <summary>The positions in a right row of the columns it adds: all but its keys.</summary>
    private readonly int[] _added;

    private JoinPlan(int[] leftKeys, int[] rightKeys, int leftCount, int[] added, List<string> headers)
    {
        _leftKeys = leftKeys;
        _rightKeys = rightKeys;
        _leftCount = leftCount;
        _added = added;
        Headers = headers;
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
                ? PositionIn(leftHeaders, ColumnIdentifier.ByName(key.OutputColumnName), "left")
                : PositionIn(leftHeaders, key.LeftColumn, "left")).ToArray();
        var rightKeys = keys.Select(key => PositionIn(rightHeaders, key.RightColumn, "right")).ToArray();

        var left = leftHeaders.ToArray();
        for (var i = 0; i < keys.Count; i++)
        {
            if (!string.IsNullOrEmpty(keys[i].OutputColumnName))
                left[leftKeys[i]] = keys[i].OutputColumnName!;
        }

        var taken = left.ToHashSet(StringComparer.Ordinal);
        if (taken.Count != left.Length)
        {
            throw new ValidationException(
                "The output name of a join key is the name of another column of the left file.", ValidationExceptionErrorCode.General);
        }

        var added = Enumerable.Range(0, rightHeaders.Count).Where(position => !rightKeys.Contains(position)).ToArray();
        var right = RightNames(taken, added.Select(position => rightHeaders[position]).ToArray());
        return new JoinPlan(leftKeys, rightKeys, left.Length, added, [.. left, .. right]);
    }

    /// <summary>
    /// The names the columns of the right table take beside those of the left one: their own, or a numbered one (<c>_2</c>, <c>_3</c>)
    /// where the left table has that name. The one rule of every join.
    /// </summary>
    internal static string[] RightNames(IReadOnlySet<string> left, IReadOnlyList<string> right)
    {
        // A name of the right table that is free keeps it, so a numbered name is not one of those either.
        var reserved = new HashSet<string>(left.Concat(right), StringComparer.Ordinal);
        return right.Select(name => left.Contains(name) ? NumberedName(name, reserved) : name).ToArray();
    }

    public string LeftKeyOf(string[] row) => KeyOf(row, _leftKeys);

    public string RightKeyOf(string[] row) => KeyOf(row, _rightKeys);

    /// <summary>A row of the joined table; a side with no row gives empty cells, and the key columns hold the side there is.</summary>
    public string[] RowOf(string[]? left, string[]? right)
    {
        var row = new string[Headers.Count];
        Array.Fill(row, string.Empty);
        if (left is not null)
        {
            left.CopyTo(row, 0);
        }
        else if (right is not null)
        {
            for (var i = 0; i < _leftKeys.Length; i++)
                row[_leftKeys[i]] = right[_rightKeys[i]];
        }

        for (var i = 0; right is not null && i < _added.Length; i++)
            row[_leftCount + i] = right[_added[i]];
        return row;
    }

    private static string KeyOf(string[] row, int[] positions) => positions.Length == 1
        ? row[positions[0]]
        : RowKey.Of(positions.Select(position => row[position]));

    private static int PositionIn(IReadOnlyList<string> headers, ColumnIdentifier column, string side)
    {
        for (var i = 0; column.Name is not null && i < headers.Count; i++)
        {
            if (string.Equals(headers[i], column.Name, StringComparison.Ordinal))
                return i;
        }

        if (column.Name is null && column.Index is { } index && index >= 0 && index < headers.Count)
            return index;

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
