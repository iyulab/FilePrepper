namespace FilePrepper.Tasks;

/// <summary>What a task read and wrote, counted while it did: what a caller needs to tell a run that did its work from one that only ended well.</summary>
/// <param name="Inputs">The files read, in the order they were given; one the task did not come to is not among them.</param>
/// <param name="Output">The file written; null when the task failed first or only reports.</param>
/// <param name="NamesNotInTheInput">The names given that are no column of the input, for a task that skips such names.</param>
public sealed record TaskOutcome(IReadOnlyList<InputRead> Inputs, OutputWritten? Output, IReadOnlyList<string> NamesNotInTheInput)
{
    /// <summary>The columns written that no input has, in the order of the output.</summary>
    public IReadOnlyList<string> ColumnsAdded => Output is null
        ? []
        : [.. Output.Columns.Select(column => column.Name).Except(Inputs.SelectMany(input => input.Columns), StringComparer.Ordinal)];

    /// <summary>The columns of the inputs that were not written, in the order they were read.</summary>
    public IReadOnlyList<string> ColumnsRemoved => Output is null
        ? []
        : [.. Inputs.SelectMany(input => input.Columns).Except(Output.Columns.Select(column => column.Name), StringComparer.Ordinal)];
}

/// <summary>A file a task read.</summary>
/// <param name="Path">The file, as it was given.</param>
/// <param name="Rows">How many rows it has; null when the task stopped before its end.</param>
/// <param name="Columns">Its columns.</param>
public sealed record InputRead(string Path, long? Rows, IReadOnlyList<string> Columns);

/// <summary>A file a task wrote.</summary>
/// <param name="Path">The file, as it was given.</param>
/// <param name="Rows">How many rows were written, the header not being one.</param>
/// <param name="Columns">Its columns, in their order.</param>
public sealed record OutputWritten(string Path, long Rows, IReadOnlyList<ColumnWritten> Columns);

/// <summary>A column a task wrote.</summary>
/// <param name="Name">The column.</param>
/// <param name="Empty">How many of its cells are empty or only white space.</param>
public sealed record ColumnWritten(string Name, long Empty);
