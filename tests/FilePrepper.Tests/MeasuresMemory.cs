namespace FilePrepper.Tests;

/// <summary>Tests that measure the memory of the process: run on their own, or they count what the tests beside them allocate.</summary>
[CollectionDefinition(nameof(MeasuresMemory), DisableParallelization = true)]
public class MeasuresMemory;
