namespace FilePrepper.Tasks;

/// <summary>
/// One change to the cells of one column that needs to know the column first (its mean, its gaps), for a table whose rows are read one at a
/// time: the column is looked through, and what is kept of it is the step's own and not its cells.
/// </summary>
internal abstract class ColumnStep(string column)
{
    public string Column { get; } = column;

    /// <summary>How many times the column is looked through before the step can begin.</summary>
    public virtual int Looks => 1;

    /// <summary>Called with each cell of the column in the order of the rows, once per look; null where a row has no such cell.</summary>
    public virtual void Look(int look, string? cell)
    {
    }

    /// <summary>
    /// What a cell becomes (null: nothing is written), called for each cell in the order of the rows. Each call of this gives a pass of its own:
    /// a later step of the column looks at it through this one before the rows are written.
    /// </summary>
    public abstract Func<string?, string?> Begin();

    /// <summary>
    /// Lets every step look at its column and gives what changes a row. Several steps of one column follow each other, the second seeing what the
    /// first made; all columns are looked at in the same reading of the rows, which are not changed by it.
    /// </summary>
    public static Func<Dictionary<string, string>, Dictionary<string, string>> Prepare(
        IEnumerable<ColumnStep> steps, IEnumerable<Dictionary<string, string>> rows)
    {
        var chains = steps.GroupBy(step => step.Column, StringComparer.Ordinal).Select(chain => new Chain(chain.Key, [.. chain])).ToList();
        while (true)
        {
            var looking = chains.Select(chain => (chain.Column, Look: chain.NextLook())).Where(chain => chain.Look is not null).ToList();
            if (looking.Count == 0)
                break;

            foreach (var row in rows)
            {
                foreach (var (column, look) in looking)
                    look!(row.GetValueOrDefault(column));
            }
        }

        var passes = chains.Select(chain => (chain.Column, Change: chain.Begin())).ToList();
        return row =>
        {
            foreach (var (column, change) in passes)
            {
                if (change(row.GetValueOrDefault(column)) is { } cell)
                    row[column] = cell;
            }

            return row;
        };
    }

    private sealed class Chain(string column, IReadOnlyList<ColumnStep> steps)
    {
        private int _ready;
        private int _look;

        public string Column => column;

        /// <summary>The next look of the first step that still has one, through the steps before it; null when all are ready.</summary>
        public Action<string?>? NextLook()
        {
            while (_ready < steps.Count && _look >= steps[_ready].Looks)
                (_ready, _look) = (_ready + 1, 0);
            if (_ready == steps.Count)
                return null;

            var (step, look, before) = (steps[_ready], _look++, Begin());
            return cell => step.Look(look, before(cell));
        }

        /// <summary>A new pass through the steps that are ready.</summary>
        public Func<string?, string?> Begin()
        {
            var passes = steps.Take(_ready).Select(step => step.Begin()).ToArray();
            return cell =>
            {
                foreach (var change in passes)
                    cell = change(cell);
                return cell;
            };
        }
    }
}
