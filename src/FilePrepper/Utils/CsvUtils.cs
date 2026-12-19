using System.Text;
using CsvHelper;

namespace FilePrepper.Utils;

public static class CsvUtils
{
    /// <summary>
    /// Creates a StreamReader with the appropriate encoding.
    /// When encoding is "auto", auto-detects the file encoding.
    /// </summary>
    public static StreamReader CreateReader(string path, string encoding = "auto")
    {
        var enc = EncodingDetector.ResolveEncoding(path, encoding);
        return new StreamReader(path, enc);
    }

    /// <summary>
    /// How a delimited file is read: the separator named by the file's format, a short row read as empty cells, and a
    /// malformed quote refused (the reader recovers from one by default, which turns an unclosed quote into a field that
    /// swallows the rest of the file).
    /// </summary>
    public static CsvReaderOptions ReaderOptions(bool hasHeader = true, string delimiter = ",")
    {
        return new CsvReaderOptions
        {
            HasHeader = hasHeader,
            Separator = SeparatorOf(delimiter),
            MalformedData = CsvMalformedDataHandling.Throw
        };
    }

    /// <summary>
    /// How a delimited file is written: the separator named by the file's format, a field quoted when it needs it and when it
    /// starts or ends with a space or a tab (so that a reader that trims whitespace outside quotes keeps it).
    /// </summary>
    public static CsvWriterOptions WriterOptions(string delimiter = ",")
    {
        return new CsvWriterOptions { Separator = SeparatorOf(delimiter), Quoting = CsvQuoting.WhenNeededOrWhitespace };
    }

    private static char SeparatorOf(string delimiter)
    {
        if (delimiter is not { Length: 1 })
            throw new ArgumentException($"A delimiter is one character; got \"{delimiter}\".", nameof(delimiter));
        return delimiter[0];
    }

    /// <summary>
    /// The cells of the record the reader stands on, as written. The reader must have been opened without a header
    /// (<c>ReaderOptions(hasHeader: false)</c>) so that reading moves record by record and nothing is taken as the header.
    /// </summary>
    internal static string[] CurrentRecord(CsvReader csv)
    {
        var cells = new string[csv.FieldCount];
        for (var i = 0; i < cells.Length; i++)
            cells[i] = csv.GetString(i);
        return cells;
    }

    /// <summary>The pipeline readers take the first record as the header; a file said to have none was never readable there.</summary>
    internal static void RequireHeader(bool hasHeader, string reader)
    {
        if (!hasHeader)
            throw new NotSupportedException($"{reader} reads the first record of a delimited file as its header; a file without one is not supported there.");
    }

    public static List<string> ValidateHeaders(IEnumerable<string> requiredColumns, IEnumerable<string> actualHeaders)
    {
        var errors = new List<string>();
        var headerSet = new HashSet<string>(actualHeaders);

        foreach (var column in requiredColumns)
        {
            if (!headerSet.Contains(column))
            {
                errors.Add($"Required column not found: {column}");
            }
        }

        return errors;
    }

    /// <summary>
    /// A cell read as a number — <see cref="NumberText.TryParse"/>, the one reader: finite, no separators. This used to strip every
    /// comma first, so <c>1,5</c> was 15 and <c>12,34</c> was 1234 in the commands that called it (aggregate, stats, column-interaction)
    /// and not a number in the others.
    /// </summary>
    public static bool TryParseNumeric(string? input, out double value)
    {
        value = 0;
        return !string.IsNullOrWhiteSpace(input) && NumberText.TryParse(input, out value);
    }
}
