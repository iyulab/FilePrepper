namespace FilePrepper.Tasks;

/// <summary>
/// What a task that tolerates names that are not columns of the input did with the names it was given.
/// </summary>
/// <param name="InputColumnCount">How many columns the input had.</param>
/// <param name="Matched">The named columns the input has, in the order they were named, then those found by what they hold; each once.</param>
/// <param name="NotInTheInput">The names that are not a column of the input (skipped with a warning), each once.</param>
public sealed record NamedColumnsOutcome(int InputColumnCount, IReadOnlyList<string> Matched, IReadOnlyList<string> NotInTheInput)
{
    /// <summary>
    /// The result line of a command: how many columns the names reached, and how many names reached none — the same
    /// plain "done" for a run that did everything it was asked to and one that did nothing reads as success either way.
    /// </summary>
    /// <param name="what">What happened to the matched columns, e.g. <c>"Columns removed"</c>.</param>
    /// <param name="left">Whether to say how many columns are left (a removal changes the count).</param>
    /// <param name="outputPath">The written file.</param>
    public string Summary(string what, bool left, string outputPath)
    {
        var line = $"{what}: {Matched.Count} of {InputColumnCount}";
        if (left)
            line += $", {InputColumnCount - Matched.Count} left";
        if (NotInTheInput.Count > 0)
            line += NotInTheInput.Count == 1
                ? "; 1 name is not a column of the input"
                : $"; {NotInTheInput.Count} names are not columns of the input";
        return $"{line}: {outputPath}";
    }
}
