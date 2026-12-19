namespace FilePrepper.Tasks;

/// <summary>The columns a task that removes columns found, and why: what a report-only run is for.</summary>
/// <param name="Rows">How many rows were read.</param>
/// <param name="InputColumnCount">How many columns the input has.</param>
/// <param name="Columns">The columns found, in the order of the file.</param>
public sealed record ColumnReport(long Rows, int InputColumnCount, IReadOnlyList<ColumnFinding> Columns);

/// <summary>A column that was found.</summary>
/// <param name="Column">The column.</param>
/// <param name="Reason">Why it was found: <c>constant</c> or <c>low-variety</c>, <c>named</c>, or the conditions it meets.</param>
/// <param name="Distinct">How many different texts it holds, an empty cell being one.</param>
/// <param name="Missing">The share of the rows with no value in it, from 0 to 1.</param>
public sealed record ColumnFinding(string Column, string Reason, int Distinct, double Missing);
