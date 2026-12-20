namespace FilePrepper.Pipeline;

/// <summary>The cells of a column a step of <see cref="DataPipeline"/> could not read as what it was told they are. Empty cells are not among them.</summary>
/// <param name="Column">The column.</param>
/// <param name="Count">How many there are.</param>
/// <param name="First">The first of them, as it is written.</param>
public sealed record UnreadCells(string Column, int Count, string First);
