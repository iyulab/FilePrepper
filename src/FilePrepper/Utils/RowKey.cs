namespace FilePrepper.Utils;

/// <summary>Several cells as one key to look a row up by.</summary>
internal static class RowKey
{
    /// <summary>Stands between the cells: no data cell holds it, so ("a|b", "c") and ("a", "b|c") stay apart.</summary>
    private const char Separator = '\u001F';

    public static string Of(IEnumerable<string> cells) => string.Join(Separator, cells);
}
