using CsvHelper;

namespace FilePrepper.Utils;

/// <summary>
/// A delimited file read one row at a time, for a task that can answer from a single pass: the column names are known once it
/// is open, and only the row it stands on is held. Names and cells come in NFC and the same files are refused as when the whole
/// table is read.
/// </summary>
public sealed class DelimitedRows : IDisposable
{
    private readonly StreamReader _reader;
    private readonly CsvReader _csv;

    /// <summary>With no header line the first record is data: the reader already stands on it when the caller asks for a row.</summary>
    private bool _standsOnAnUnreadRow;

    private DelimitedRows(StreamReader reader, CsvReader csv)
    {
        _reader = reader;
        _csv = csv;
    }

    /// <summary>The column names; their positions ("0", "1", …) when the file has no header line.</summary>
    public IReadOnlyList<string> Headers { get; private set; } = [];

    internal static DelimitedRows Open(string path, string encoding, int skipRows, bool hasHeader)
    {
        var reader = CsvUtils.CreateReader(path, encoding);
        try
        {
            // Opened without a header so that skipping reads record by record; the first record left is the header, or data.
            var csv = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: false, DataFileFormats.DelimiterFor(path)));
            var rows = new DelimitedRows(reader, csv);
            for (var i = 0; i < skipRows; i++)
                csv.Read();

            if (csv.Read())
            {
                rows.Headers = hasHeader
                    ? [.. CsvUtils.CurrentRecord(csv).Select(TextForms.Nfc)]
                    : [.. Enumerable.Range(0, csv.FieldCount).Select(i => i.ToString())];
                rows._standsOnAnUnreadRow = !hasHeader;
            }

            HeaderNames.RefuseNone(rows.Headers, path);
            HeaderNames.RefuseRepeated(rows.Headers, path);
            return rows;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>Moves to the next row; false after the last one.</summary>
    public bool Read()
    {
        var found = _standsOnAnUnreadRow || _csv.Read();
        _standsOnAnUnreadRow = false;
        if (found)
            RowsRead++;
        else
            AtTheEnd = true;
        return found;
    }

    /// <summary>How many rows were moved to so far.</summary>
    internal long RowsRead { get; private set; }

    /// <summary>Whether the file was read to its end, so that <see cref="RowsRead"/> is all of its rows.</summary>
    internal bool AtTheEnd { get; private set; }

    /// <summary>The position of a column by its name, which must be one of <see cref="Headers"/>.</summary>
    public int PositionOf(string column)
    {
        for (var i = 0; i < Headers.Count; i++)
        {
            if (string.Equals(Headers[i], column, StringComparison.Ordinal))
                return i;
        }

        throw new KeyNotFoundException($"Column not found: {column}");
    }

    /// <summary>The cell of the current row at a position of <see cref="Headers"/>.</summary>
    /// <exception cref="InvalidDataException">The row ends before that column.</exception>
    public string Cell(int position) => position < _csv.FieldCount
        ? TextForms.Nfc(_csv.GetString(position))
        : throw new InvalidDataException(
            $"A row has {_csv.FieldCount} cell(s) and none for column '{Headers[position]}' (the header has {Headers.Count}).");

    /// <summary>The cells of the current row in the order of <see cref="Headers"/>; a row that ends early gives empty cells.</summary>
    public string[] Row()
    {
        var row = new string[Headers.Count];
        for (var i = 0; i < row.Length; i++)
            row[i] = i < _csv.FieldCount ? TextForms.Nfc(_csv.GetString(i)) : string.Empty;
        return row;
    }

    public void Dispose()
    {
        _csv.Dispose();
        _reader.Dispose();
    }
}
