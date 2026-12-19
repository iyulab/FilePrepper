namespace FilePrepper.Tasks.Aggregate;

/// <summary>
/// The order a column gives the rows: as numbers when every cell that holds something is a number, as dates when every one is a
/// date, otherwise as text. That is known only when the whole column has been read, so each row is placed in all the orders still
/// possible and the one that holds is asked for at the end.
/// </summary>
internal sealed class RowOrder
{
    public bool Numbers { get; private set; } = true;

    public bool Dates { get; private set; } = true;

    /// <summary>Where a row with this cell stands; null for an empty cell, which has no place in the order.</summary>
    public Position? Read(string cell)
    {
        if (string.IsNullOrWhiteSpace(cell))
            return null;

        double number = 0;
        DateTime date = default;
        Numbers = Numbers && NumberText.TryParse(cell, out number);
        Dates = Dates && DateTime.TryParse(cell, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date);
        return new Position(number, date, cell.Trim());
    }

    public readonly record struct Position(double Number, DateTime Date, string Text);
}

/// <summary>
/// The first and the last cell of a group. Cells that tie stay in the order they came. A row whose place is not known is neither while
/// the group has one whose place is; a group with none goes by the order its rows came.
/// </summary>
internal sealed class FirstAndLast
{
    private Ends<double> _byNumber;
    private Ends<DateTime> _byDate;
    private Ends<string> _byText;

    // Of the rows with no place in the order - all of them when there is no order column.
    private string? _firstUnplaced;
    private string? _lastUnplaced;

    public void Add(string cell, RowOrder.Position? position)
    {
        if (position is not { } at)
        {
            _firstUnplaced ??= cell;
            _lastUnplaced = cell;
            return;
        }

        _byNumber.Add(at.Number, cell, Comparer<double>.Default);
        _byDate.Add(at.Date, cell, Comparer<DateTime>.Default);
        _byText.Add(at.Text, cell, StringComparer.Ordinal);
    }

    public string? First(RowOrder? order) => Placed(order).First ?? _firstUnplaced;

    public string? Last(RowOrder? order) => Placed(order).Last ?? _lastUnplaced;

    private (string? First, string? Last) Placed(RowOrder? order) => order switch
    {
        null => (null, null),
        { Numbers: true } => (_byNumber.First, _byNumber.Last),
        { Dates: true } => (_byDate.First, _byDate.Last),
        _ => (_byText.First, _byText.Last),
    };

    private struct Ends<T>
    {
        private T _lowest;
        private T _highest;

        public string? First { get; private set; }

        public string? Last { get; private set; }

        public void Add(T at, string cell, IComparer<T> comparer)
        {
            if (First is null || comparer.Compare(at, _lowest) < 0)
                (_lowest, First) = (at, cell);
            if (Last is null || comparer.Compare(at, _highest) >= 0)
                (_highest, Last) = (at, cell);
        }
    }
}
