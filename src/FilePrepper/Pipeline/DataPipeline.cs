using FilePrepper.Tasks.Merge;
using CsvHelper;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.ValueReplace;
using FilePrepper.Utils;
using FilePrepper.Tasks.WindowOps;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FilePrepper.Pipeline;

/// <summary>
/// Fluent API for chaining data transformations without file I/O overhead
/// </summary>
public class DataPipeline
{
    private readonly List<Dictionary<string, string>> _rows;
    private readonly List<string> _columnNames;

    internal DataPipeline(IEnumerable<Dictionary<string, string>> rows, IEnumerable<string> columnNames)
    {
        _rows = rows.ToList();
        _columnNames = columnNames.ToList();
    }

    #region Factory Methods

    /// <summary>
    /// Create pipeline from CSV file
    /// </summary>
    /// <param name="path">CSV file path</param>
    /// <param name="hasHeader">Whether the file has a header row (default: true)</param>
    /// <param name="encoding">File encoding name, or "auto" to auto-detect (default: "auto" — handles UTF-8/BOM/CP949/EUC-KR)</param>
    public static async Task<DataPipeline> FromCsvAsync(string path, bool hasHeader = true, string encoding = "auto")
    {
        using var reader = CsvUtils.CreateReader(path, encoding);
        CsvUtils.RequireHeader(hasHeader, nameof(FromCsvAsync));
        using var csv = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: true, DataFileFormats.DelimiterFor(path)));

        var rows = new List<Dictionary<string, string>>();
        var headers = new List<string>();

        await csv.ReadHeaderAsync();
        headers.AddRange(csv.Headers.Select(TextForms.Nfc));
        HeaderNames.RefuseRepeated(headers, path);

        while (await csv.ReadAsync())
        {
            var row = new Dictionary<string, string>();
            for (var column = 0; column < headers.Count; column++)
            {
                row[headers[column]] = TextForms.Nfc(csv.GetString(column));
            }
            rows.Add(row);
        }

        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Create pipeline from in-memory data. The columns are those of all the rows, in the order they are met; a row without one has an empty
    /// cell there. The pipeline changes the rows it is given in place.
    /// </summary>
    public static DataPipeline FromData(IEnumerable<Dictionary<string, string>> data)
    {
        var dataList = data.ToList();
        if (!dataList.Any())
        {
            return new DataPipeline(Enumerable.Empty<Dictionary<string, string>>(), Enumerable.Empty<string>());
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var columns = new List<string>();
        foreach (var name in dataList.SelectMany(row => row.Keys))
        {
            if (seen.Add(name))
                columns.Add(name);
        }

        return new DataPipeline(dataList, columns);
    }

    /// <summary>
    /// Create pipeline from rows it may not change — a <see cref="DataFrame"/>'s, for one. A pipeline changes its
    /// rows in place, so it works on copies of these.
    /// </summary>
    public static DataPipeline FromData(IEnumerable<IReadOnlyDictionary<string, string>> data)
        => FromData(data.Select(row => new Dictionary<string, string>(row)));

    /// <summary>
    /// Create pipeline from Excel file (.xls, .xlsx)
    /// </summary>
    public static async Task<DataPipeline> FromExcelAsync(string path, bool hasHeader = true, string? sheetName = null, int sheetIndex = 0)
    {
        var (rows, headers) = await ExcelUtils.ReadExcelFileAsync(path, hasHeader, sheetName, sheetIndex);
        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Create pipeline from an Apache Parquet file. A struct column becomes one column per leaf,
    /// named by its dotted path (<c>labels.label</c>); a list or map column holds JSON text.
    /// </summary>
    public static async Task<DataPipeline> FromParquetAsync(string path)
    {
        var (rows, headers) = await ParquetUtils.ReadParquetFileAsync(path);
        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Create pipeline from a folder of data files in one format — the shape of exports that write a
    /// file per record or per day. The files are those <see cref="DataFileFormats.FilesIn"/> lists
    /// (readable ones, by file name), each read exactly as <see cref="FromFileAsync"/> reads it alone,
    /// and their rows follow one another in that order. Columns are matched by name and keep the first
    /// file's order.
    /// </summary>
    /// <exception cref="InvalidDataException">The folder holds no data file, files of more than one
    /// format, or a file whose columns are not the first file's.</exception>
    public static async Task<DataPipeline> FromDirectoryAsync(string directory, string? jsonRecordPath = null)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Folder not found: {directory}");

        var files = DataFileFormats.FilesIn(directory);
        if (files.Count == 0)
            throw new InvalidDataException(
                $"No data file in {directory}; FilePrepper reads {string.Join(", ", DataFileFormats.ReadableExtensions)}.");

        var format = DataFileFormats.FromPath(files[0]);
        var other = files.FirstOrDefault(f => DataFileFormats.FromPath(f) != format);
        if (other is not null)
            throw new InvalidDataException(
                $"A folder is read as one table only when its files share a format: {Path.GetFileName(files[0])} is " +
                $"{format}, {Path.GetFileName(other)} is {DataFileFormats.FromPath(other)}.");

        var rows = new List<Dictionary<string, string>>();
        List<string>? headers = null;
        foreach (var file in files)
        {
            var part = await FromFileAsync(file, jsonRecordPath);
            if (headers is null)
            {
                headers = part._columnNames.ToList();
            }
            else if (!part._columnNames.ToHashSet(StringComparer.Ordinal).SetEquals(headers))
            {
                var missing = headers.Except(part._columnNames, StringComparer.Ordinal);
                var extra = part._columnNames.Except(headers, StringComparer.Ordinal);
                throw new InvalidDataException(
                    $"{Path.GetFileName(file)} does not have the columns of {Path.GetFileName(files[0])}: " +
                    $"missing [{string.Join(", ", missing)}], extra [{string.Join(", ", extra)}].");
            }
            rows.AddRange(part._rows);
        }

        return new DataPipeline(rows, headers!);
    }

    /// <summary>
    /// Create pipeline from an SVMlight / libsvm file — <c>label</c>, <c>qid</c> when grouped, and one
    /// <c>f&lt;index&gt;</c> column per feature index (<see cref="SvmLightUtils.ReadSvmLightFileAsync"/>).
    /// </summary>
    public static async Task<DataPipeline> FromSvmLightAsync(string path)
    {
        var (rows, headers) = await SvmLightUtils.ReadSvmLightFileAsync(path);
        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Create pipeline from a file, choosing the reader by its extension
    /// (<see cref="DataFileFormats.FromPath"/>): Excel, Parquet, JSON, SVMlight, TSV, and CSV otherwise.
    /// <paramref name="jsonRecordPath"/> applies to JSON only — see <see cref="FromJsonAsync"/>.
    /// </summary>
    public static Task<DataPipeline> FromFileAsync(string path, string? jsonRecordPath = null) =>
        DataFileFormats.FromPath(path) switch
        {
            DataFileFormat.Excel => FromExcelAsync(path),
            DataFileFormat.Parquet => FromParquetAsync(path),
            DataFileFormat.Json => FromJsonAsync(path, jsonRecordPath),
            DataFileFormat.SvmLight => FromSvmLightAsync(path),
            _ => FromCsvAsync(path)
        };

    /// <summary>
    /// Create pipeline from a JSON file: an array of objects, or — with <paramref name="recordPath"/> —
    /// the objects of the nested array that dotted path leads to, each carrying the fields of the items it
    /// was reached through (<see cref="JsonUtils.ReadJsonFileAsync"/>).
    /// </summary>
    public static async Task<DataPipeline> FromJsonAsync(string path, string? recordPath = null)
    {
        var (rows, headers) = await JsonUtils.ReadJsonFileAsync(path, recordPath);
        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Create pipeline from XML file (simple flat structure: root/row/column)
    /// </summary>
    public static async Task<DataPipeline> FromXmlAsync(string path, string rowElement = "row")
    {
        var xmlContent = await File.ReadAllTextAsync(path);
        var doc = XDocument.Parse(xmlContent);
        var rowElements = doc.Descendants(rowElement).ToList();

        if (!rowElements.Any())
        {
            return new DataPipeline(Enumerable.Empty<Dictionary<string, string>>(), Enumerable.Empty<string>());
        }

        var headers = rowElements.First()
            .Elements()
            .Select(e => e.Name.LocalName)
            .ToList();

        var rows = rowElements.Select(rowElem =>
        {
            var row = new Dictionary<string, string>();
            foreach (var elem in rowElem.Elements())
            {
                row[elem.Name.LocalName] = elem.Value;
            }
            return row;
        }).ToList();

        TextForms.Canonicalize(rows, headers);
        return new DataPipeline(rows, headers);
    }

    /// <summary>
    /// Concatenate multiple CSV files matching a pattern into a single DataPipeline
    /// </summary>
    /// <param name="pattern">File pattern (e.g., "*.csv", "kemp-*.csv")</param>
    /// <param name="directory">Directory containing files (default: current directory)</param>
    /// <param name="hasHeader">Whether files have header rows (default: true)</param>
    /// <param name="addSourceColumn">Add column tracking source filename (default: false)</param>
    /// <param name="sourceColumnName">Name for source tracking column (default: "SourceFile")</param>
    /// <param name="encoding">File encoding name, or "auto" to auto-detect (default: "auto" — handles UTF-8/BOM/CP949/EUC-KR)</param>
    /// <returns>DataPipeline with concatenated data from all matching files</returns>
    /// <exception cref="ArgumentException">The files have a column of the name of the source column.</exception>
    public static async Task<DataPipeline> ConcatCsvAsync(
        string pattern,
        string? directory = null,
        bool hasHeader = true,
        bool addSourceColumn = false,
        string sourceColumnName = "SourceFile",
        string encoding = "auto")
    {
        // Get target directory
        var targetDir = string.IsNullOrEmpty(directory) ? Directory.GetCurrentDirectory() : directory;

        // Find all matching files and sort alphabetically for predictable order
        var files = Directory.GetFiles(targetDir, pattern)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToList();

        if (!files.Any())
        {
            // No files matched - return empty pipeline with warning
            Console.WriteLine($"Warning: No files matched pattern '{pattern}' in directory '{targetDir}'");
            return new DataPipeline(Enumerable.Empty<Dictionary<string, string>>(), Enumerable.Empty<string>());
        }

        var allRows = new List<Dictionary<string, string>>();
        List<string>? headers = null;
        List<string> dataHeaders = [];
        // A name the caller chose that is taken: said as it is everywhere in the pipeline, not as a file that could not be read.
        string? taken = null;

        foreach (var filePath in files)
        {
            var fileName = Path.GetFileName(filePath);

            try
            {
                using var reader = CsvUtils.CreateReader(filePath, encoding);
                CsvUtils.RequireHeader(hasHeader, "Concatenating delimited files");
                using var csv = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: true));

                await csv.ReadHeaderAsync();
                var currentHeaders = csv.Headers.Select(TextForms.Nfc).ToList();
                HeaderNames.RefuseRepeated(currentHeaders, filePath);

                // First file: establish schema
                if (headers == null)
                {
                    string[] added = addSourceColumn ? [sourceColumnName] : [];
                    taken = HeaderNames.Taken(added, currentHeaders, "Give the source column another name.");
                    if (taken is not null)
                        throw new ArgumentException(taken, nameof(sourceColumnName));
                    dataHeaders = currentHeaders;
                    headers = [.. currentHeaders, .. added];
                }
                else
                {
                    // Subsequent files: validate headers match
                    if (!currentHeaders.SequenceEqual(dataHeaders))
                    {
                        throw new InvalidOperationException(
                            $"Header mismatch in file '{fileName}'. " +
                            $"Expected: [{string.Join(", ", dataHeaders)}], " +
                            $"Found: [{string.Join(", ", currentHeaders)}]");
                    }
                }

                // Read and concatenate rows
                while (await csv.ReadAsync())
                {
                    var row = new Dictionary<string, string>();

                    // Read actual data columns from CSV
                    for (var column = 0; column < currentHeaders.Count; column++)
                    {
                        row[currentHeaders[column]] = TextForms.Nfc(csv.GetString(column));
                    }

                    // Add source column if requested (not from CSV, generated)
                    if (addSourceColumn)
                    {
                        row[sourceColumnName] = fileName;
                    }

                    allRows.Add(row);
                }
            }
            catch (Exception ex) when (ex is not InvalidOperationException && taken is null)
            {
                throw new InvalidOperationException(
                    $"Error reading file '{fileName}': {ex.Message}", ex);
            }
        }

        return new DataPipeline(allRows, headers ?? new List<string>());
    }

    /// <summary>
    /// Concatenate multiple CSV files with automatic filename metadata extraction
    /// </summary>
    /// <param name="pattern">File pattern (e.g., "*.csv", "sensor-*.csv")</param>
    /// <param name="directory">Directory containing files (default: current directory)</param>
    /// <param name="hasHeader">Whether files have header rows (default: true)</param>
    /// <param name="metadataOptions">Options for metadata extraction from filenames</param>
    /// <param name="encoding">File encoding name, or "auto" to auto-detect (default: "auto" — handles UTF-8/BOM/CP949/EUC-KR)</param>
    /// <returns>DataPipeline with concatenated data and extracted metadata columns</returns>
    /// <exception cref="ArgumentException">The files have a column of the name of a metadata column.</exception>
    /// <example>
    /// // Extract date from sensor-2021.09.06.csv, sensor-2021.09.07.csv
    /// var data = await DataPipeline.ConcatCsvAsync(
    ///     "sensor-*.csv",
    ///     "dataset/",
    ///     metadataOptions: new FilenameMetadataOptions
    ///     {
    ///         Preset = FilenameMetadataPreset.SensorDate
    ///     });
    /// </example>
    public static async Task<DataPipeline> ConcatCsvAsync(
        string pattern,
        string? directory,
        bool hasHeader,
        FilenameMetadataOptions metadataOptions,
        string encoding = "auto")
    {
        var targetDir = string.IsNullOrEmpty(directory) ? Directory.GetCurrentDirectory() : directory;
        var files = Directory.GetFiles(targetDir, pattern)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToList();

        if (!files.Any())
        {
            Console.WriteLine($"Warning: No files matched pattern '{pattern}' in directory '{targetDir}'");
            return new DataPipeline(Enumerable.Empty<Dictionary<string, string>>(), Enumerable.Empty<string>());
        }

        var allRows = new List<Dictionary<string, string>>();
        List<string>? headers = null;
        List<string> dataHeaders = [];
        // A name the caller chose that is taken: said as it is everywhere in the pipeline, not as a file that could not be read.
        string? taken = null;
        var metadataHeaders = new List<string>();

        // Build metadata headers based on options
        if (metadataOptions.AddSourceColumn)
        {
            metadataHeaders.Add(metadataOptions.SourceColumnName);
        }

        // Add preset-specific headers
        var presetPatterns = GetPresetPatterns(metadataOptions.Preset);
        foreach (var (columnName, _) in presetPatterns)
        {
            if (!metadataHeaders.Contains(columnName))
            {
                metadataHeaders.Add(columnName);
            }
        }

        // Add custom pattern headers
        if (metadataOptions.CustomPatterns != null)
        {
            foreach (var columnName in metadataOptions.CustomPatterns.Keys)
            {
                if (!metadataHeaders.Contains(columnName))
                {
                    metadataHeaders.Add(columnName);
                }
            }
        }

        // Add date column if date pattern specified
        if (!string.IsNullOrEmpty(metadataOptions.DatePattern))
        {
            if (!metadataHeaders.Contains(metadataOptions.DateColumnName))
            {
                metadataHeaders.Add(metadataOptions.DateColumnName);
            }
        }

        foreach (var filePath in files)
        {
            var fileName = Path.GetFileName(filePath);
            var metadata = ExtractFilenameMetadata(fileName, metadataOptions);

            try
            {
                using var reader = CsvUtils.CreateReader(filePath, encoding);
                CsvUtils.RequireHeader(hasHeader, "Concatenating delimited files");
                using var csv = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: true));

                await csv.ReadHeaderAsync();
                var currentHeaders = csv.Headers.Select(TextForms.Nfc).ToList();
                HeaderNames.RefuseRepeated(currentHeaders, filePath);

                if (headers == null)
                {
                    taken = HeaderNames.Taken(metadataHeaders, currentHeaders, "Give the metadata columns other names.");
                    if (taken is not null)
                        throw new ArgumentException(taken, nameof(metadataOptions));
                    dataHeaders = currentHeaders;
                    headers = [.. currentHeaders, .. metadataHeaders];
                }
                else
                {
                    if (!currentHeaders.SequenceEqual(dataHeaders))
                    {
                        throw new InvalidOperationException(
                            $"Header mismatch in file '{fileName}'. " +
                            $"Expected: [{string.Join(", ", dataHeaders)}], " +
                            $"Found: [{string.Join(", ", currentHeaders)}]");
                    }
                }

                while (await csv.ReadAsync())
                {
                    var row = new Dictionary<string, string>();

                    for (var column = 0; column < currentHeaders.Count; column++)
                    {
                        row[currentHeaders[column]] = TextForms.Nfc(csv.GetString(column));
                    }

                    // Add metadata columns
                    foreach (var (key, value) in metadata)
                    {
                        row[key] = value;
                    }

                    allRows.Add(row);
                }
            }
            catch (Exception ex) when (ex is not InvalidOperationException && taken is null)
            {
                throw new InvalidOperationException(
                    $"Error reading file '{fileName}': {ex.Message}", ex);
            }
        }

        return new DataPipeline(allRows, headers ?? new List<string>());
    }

    /// <summary>
    /// Extract metadata from filename based on options
    /// </summary>
    private static Dictionary<string, string> ExtractFilenameMetadata(string filename, FilenameMetadataOptions options)
    {
        var metadata = new Dictionary<string, string>();

        // Add source filename
        if (options.AddSourceColumn)
        {
            metadata[options.SourceColumnName] = filename;
        }

        // Apply preset patterns
        var presetPatterns = GetPresetPatterns(options.Preset);
        foreach (var (columnName, pattern) in presetPatterns)
        {
            var match = Regex.Match(filename, pattern, RegexOptions.IgnoreCase);
            if (match.Success && match.Groups.Count > 1)
            {
                metadata[columnName] = match.Groups[1].Value;
            }
            else
            {
                metadata[columnName] = string.Empty;
            }
        }

        // Apply custom patterns
        if (options.CustomPatterns != null)
        {
            foreach (var (columnName, pattern) in options.CustomPatterns)
            {
                var match = Regex.Match(filename, pattern, RegexOptions.IgnoreCase);
                if (match.Success && match.Groups.Count > 1)
                {
                    metadata[columnName] = match.Groups[1].Value;
                }
                else
                {
                    metadata[columnName] = string.Empty;
                }
            }
        }

        // Extract date if pattern specified
        if (!string.IsNullOrEmpty(options.DatePattern))
        {
            var dateValue = ExtractDateFromFilename(filename, options.DatePattern);
            metadata[options.DateColumnName] = dateValue;
        }

        return metadata;
    }

    /// <summary>
    /// Get regex patterns for preset metadata types
    /// </summary>
    private static List<(string ColumnName, string Pattern)> GetPresetPatterns(FilenameMetadataPreset preset)
    {
        return preset switch
        {
            FilenameMetadataPreset.DateOnly => new List<(string, string)>
            {
                ("FileDate", @"(\d{4}[.\-]?\d{2}[.\-]?\d{2})")
            },
            FilenameMetadataPreset.SensorDate => new List<(string, string)>
            {
                ("FileDate", @"(\d{4}\.\d{2}\.\d{2})")
            },
            FilenameMetadataPreset.Manufacturing => new List<(string, string)>
            {
                ("BatchId", @"batch[_\-]?(\d+)"),
                ("Category", @"(normal|outlier|train|test|valid)")
            },
            FilenameMetadataPreset.Category => new List<(string, string)>
            {
                ("Category", @"(normal|outlier|train|test|valid)")
            },
            _ => new List<(string, string)>()
        };
    }

    /// <summary>
    /// Extract and format date from filename
    /// </summary>
    private static string ExtractDateFromFilename(string filename, string datePattern)
    {
        // Common date patterns to try
        var patterns = new[]
        {
            (@"(\d{4})\.(\d{2})\.(\d{2})", "yyyy.MM.dd"),    // 2021.09.06
            (@"(\d{4})-(\d{2})-(\d{2})", "yyyy-MM-dd"),      // 2021-09-06
            (@"(\d{4})(\d{2})(\d{2})", "yyyyMMdd"),          // 20210906
            (@"(\d{2})\.(\d{2})\.(\d{4})", "dd.MM.yyyy"),    // 06.09.2021
            (@"(\d{2})-(\d{2})-(\d{4})", "dd-MM-yyyy"),      // 06-09-2021
        };

        foreach (var (regex, format) in patterns)
        {
            if (datePattern.Equals(format, StringComparison.OrdinalIgnoreCase) ||
                datePattern.Replace(".", "\\.").Equals(regex, StringComparison.OrdinalIgnoreCase))
            {
                var match = Regex.Match(filename, regex);
                if (match.Success)
                {
                    try
                    {
                        if (format.StartsWith("yyyy", StringComparison.Ordinal))
                        {
                            var year = int.Parse(match.Groups[1].Value);
                            var month = int.Parse(match.Groups[2].Value);
                            var day = int.Parse(match.Groups[3].Value);
                            return DateText.Format(new DateTime(year, month, day), "yyyy-MM-dd");
                        }
                        else
                        {
                            var day = int.Parse(match.Groups[1].Value);
                            var month = int.Parse(match.Groups[2].Value);
                            var year = int.Parse(match.Groups[3].Value);
                            return DateText.Format(new DateTime(year, month, day), "yyyy-MM-dd");
                        }
                    }
                    catch
                    {
                        return match.Value;
                    }
                }
            }
        }

        // Try generic extraction
        var genericMatch = Regex.Match(filename, @"(\d{4}[.\-]?\d{2}[.\-]?\d{2})");
        return genericMatch.Success ? genericMatch.Groups[1].Value : string.Empty;
    }

    #endregion

    #region Properties

    /// <summary>Number of rows currently in the pipeline.</summary>
    public int RowCount => _rows.Count;

    /// <summary>Column names in order, including columns added by earlier steps.</summary>
    public IReadOnlyList<string> ColumnNames => _columnNames.AsReadOnly();

    #endregion

    #region Transformation Methods

    /// <summary>
    /// Add a computed column
    /// </summary>
    public DataPipeline AddColumn(string columnName, Func<Dictionary<string, string>, string> valueSelector)
    {
        if (!_columnNames.Contains(columnName))
        {
            _columnNames.Add(columnName);
        }

        foreach (var row in _rows)
        {
            row[columnName] = valueSelector(row);
        }

        return this;
    }

    /// <summary>
    /// Remove columns
    /// </summary>
    public DataPipeline RemoveColumns(params string[] columnNames)
    {
        RefuseMissing(columnNames, nameof(columnNames));
        foreach (var colName in columnNames)
        {
            _columnNames.Remove(colName);
            foreach (var row in _rows)
            {
                row.Remove(colName);
            }
        }

        return this;
    }

    /// <summary>
    /// Rename a column
    /// </summary>
    /// <exception cref="ArgumentException">Another column has the new name.</exception>
    public DataPipeline RenameColumn(string oldName, string newName)
    {
        RefuseMissing([oldName], nameof(oldName));
        if (oldName == newName)
            return this;
        RefuseTaken([newName], "Rename or remove that column first.", nameof(newName));

        var index = _columnNames.IndexOf(oldName);
        if (index >= 0)
        {
            _columnNames[index] = newName;
        }

        foreach (var row in _rows)
        {
            if (row.TryGetValue(oldName, out var value))
            {
                row.Remove(oldName);
                row[newName] = value;
            }
        }

        return this;
    }

    /// <summary>
    /// Filter rows by predicate
    /// </summary>
    /// <returns>New DataPipeline with rows of its own: changing it leaves this one as it is</returns>
    public DataPipeline FilterRows(Func<Dictionary<string, string>, bool> predicate)
    {
        return new DataPipeline(CopiesOf(_rows.Where(predicate)), _columnNames);
    }

    /// <summary>
    /// Strip carriage return (\r) characters from all field values.
    /// Useful for cleaning data from external sources with mixed line endings.
    /// </summary>
    public DataPipeline StripCarriageReturn()
    {
        var cleanedRows = _rows.Select(row =>
            row.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Contains('\r') ? kvp.Value.Replace("\r", "") : kvp.Value
            )).ToList();

        return new DataPipeline(cleanedRows, _columnNames);
    }

    /// <summary>
    /// Remove duplicate rows based on specified key columns or all columns
    /// </summary>
    /// <param name="keyColumns">Columns to use for duplicate detection. If null or empty, uses all columns.</param>
    /// <param name="keepFirst">If true, keeps the first occurrence; if false, keeps the last occurrence.</param>
    /// <returns>New DataPipeline with duplicates removed</returns>
    public DataPipeline DropDuplicates(string[]? keyColumns = null, bool keepFirst = true)
    {
        if (_rows.Count == 0)
        {
            return new DataPipeline(_rows, _columnNames);
        }

        // Determine columns to check for duplicates
        var columnsToCheck = (keyColumns != null && keyColumns.Length > 0)
            ? keyColumns.ToList()
            : _columnNames.ToList();

        // Validate that all specified columns exist
        foreach (var col in columnsToCheck)
        {
            if (!_columnNames.Contains(col))
            {
                throw new ArgumentException(
                    $"Column '{col}' not found. Available columns: {string.Join(", ", _columnNames)}",
                    nameof(keyColumns));
            }
        }

        var processedRows = new List<Dictionary<string, string>>();
        var seen = new HashSet<string>();

        // Process in appropriate order based on keepFirst setting
        var rowsToProcess = keepFirst ? _rows : _rows.AsEnumerable().Reverse();

        foreach (var row in rowsToProcess)
        {
            // Create composite key from selected columns
            var key = RowKey.Of(columnsToCheck.Select(col =>
                row.TryGetValue(col, out var val) ? val : string.Empty));

            if (seen.Add(key))
            {
                processedRows.Add(row);
            }
        }

        // Restore original order if we processed in reverse
        if (!keepFirst)
        {
            processedRows.Reverse();
        }

        return new DataPipeline(CopiesOf(processedRows), _columnNames);
    }

    /// <summary>
    /// Normalize numeric columns in place. A cell that is not a number stays as it is.
    /// </summary>
    /// <param name="columns">Columns to normalize.</param>
    /// <param name="method">Min-max, z-score (the deviation divides by n) or robust (distance from the median in interquartile ranges).</param>
    /// <param name="minValue">What the least value becomes; for <see cref="NormalizationMethod.MinMax"/>.</param>
    /// <param name="maxValue">What the greatest value becomes; for <see cref="NormalizationMethod.MinMax"/>.</param>
    /// <returns>DataPipeline for chaining</returns>
    /// <exception cref="InvalidOperationException">The method is <see cref="NormalizationMethod.Robust"/> and a column's interquartile range is zero.</exception>
    public DataPipeline Normalize(string[] columns, NormalizationMethod method, double minValue = 0, double maxValue = 1)
    {
        RefuseMissing(columns, nameof(columns));

        // Every column is read before any is changed, and once however often it is named.
        var scales = columns.Distinct(StringComparer.Ordinal).Select(column => (column, scale: ScaleOf(column, method, minValue, maxValue))).ToList();
        foreach (var row in _rows)
        {
            foreach (var (column, scale) in scales)
            {
                if (row.TryGetValue(column, out var text) && NumberText.TryParse(text, out var value))
                    row[column] = NumberText.Format(scale(value));
            }
        }

        return this;
    }

    private Func<double, double> ScaleOf(string column, NormalizationMethod method, double low, double high)
    {
        var values = GetColumnValues(column).Where(text => NumberText.TryParse(text, out _)).Select(NumberText.Parse).ToList();
        if (values.Count == 0)
            return value => value;

        switch (method)
        {
            case NormalizationMethod.MinMax:
                var (min, range) = (values.Min(), values.Max() - values.Min());
                return value => range == 0 ? low : (value - min) / range * (high - low) + low;
            case NormalizationMethod.ZScore:
                var (mean, deviation) = (values.Average(), MathUtils.CalculateStandardDeviation(values));
                return value => deviation == 0 ? 0 : (value - mean) / deviation;
            case NormalizationMethod.Robust:
                var stats = SpreadOf(column);
                return value => (value - stats.Median) / stats.IQR;
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, "Not a normalization method.");
        }
    }

    /// <summary>The statistics of a column for <see cref="NormalizationMethod.Robust"/>, which divides by its interquartile range.</summary>
    private ColumnStatistics SpreadOf(string column)
    {
        var stats = GetStatistics(column);
        return stats.IQR != 0 ? stats : throw new InvalidOperationException(
            $"Cannot apply Robust normalization: column '{column}' has zero IQR (Q1 = Q3 = {stats.Q1})");
    }

    /// <summary>
    /// Fill missing values. A value is missing when the row has no such key or the text is empty or white space.
    /// </summary>
    /// <param name="columns">Columns to fill.</param>
    /// <param name="method">How each gap is filled — see <see cref="FillMethod"/>. A column the method cannot read (no number for
    /// <see cref="FillMethod.Mean"/> and <see cref="FillMethod.Median"/>, no value at all for the others) is left as it is.</param>
    /// <param name="constantValue">The text <see cref="FillMethod.Constant"/> writes; required for that method.</param>
    /// <returns>DataPipeline for chaining</returns>
    /// <exception cref="ArgumentException"><paramref name="method"/> is <see cref="FillMethod.Constant"/> and no value was given.</exception>
    public DataPipeline FillMissing(string[] columns, FillMethod method, string? constantValue = null)
    {
        if (method == FillMethod.Constant && constantValue is null)
            throw new ArgumentException("FillMethod.Constant needs the constant to write.", nameof(constantValue));
        if (!Enum.IsDefined(method))
            throw new ArgumentOutOfRangeException(nameof(method), method, "Not a fill method.");
        RefuseMissing(columns, nameof(columns));

        foreach (var col in columns)
        {
            switch (method)
            {
                case FillMethod.Forward:
                    {
                        string? last = null;
                        foreach (var row in _rows)
                        {
                            if (IsMissing(row, col)) { if (last is not null) row[col] = last; }
                            else last = row[col];
                        }
                        break;
                    }
                case FillMethod.Backward:
                    {
                        string? next = null;
                        for (var i = _rows.Count - 1; i >= 0; i--)
                        {
                            if (IsMissing(_rows[i], col)) { if (next is not null) _rows[i][col] = next; }
                            else next = _rows[i][col];
                        }
                        break;
                    }
                default:
                    {
                        var fillValue = FillValueFor(col, method, constantValue);
                        if (fillValue is null)
                            break;
                        foreach (var row in _rows.Where(r => IsMissing(r, col)))
                            row[col] = fillValue;
                        break;
                    }
            }
        }

        return this;
    }

    /// <summary>
    /// Replace whole cells by what they hold: a code that stands for "unknown" by an empty cell, several spellings by one. The CLI's
    /// <c>replace</c> does the same.
    /// </summary>
    /// <param name="columns">Columns to look in.</param>
    /// <param name="replacements">What a cell holds and what it becomes; an empty text makes the cell missing. A number stands for every
    /// spelling of it (<c>99</c> is also <c>99.0</c>) unless that spelling is listed itself or begins with a zero (<c>007</c> is a code, not 7);
    /// any other text is compared as it is written, case included. Each cell is replaced at most once.</param>
    /// <returns>DataPipeline for chaining</returns>
    /// <exception cref="ArgumentException">A column is not one of the pipeline's, or there is nothing to replace.</exception>
    public DataPipeline ReplaceValues(string[] columns, IReadOnlyDictionary<string, string> replacements)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(replacements);
        if (replacements.Count == 0)
            throw new ArgumentException("No value to replace was given.", nameof(replacements));
        var unknown = columns.Where(c => !_columnNames.Contains(c)).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"Not a column: {string.Join(", ", unknown)} (columns: {string.Join(", ", _columnNames)}).", nameof(columns));

        var byColumn = columns.Distinct(StringComparer.Ordinal)
            .Select(c => new ColumnReplaceMethod { ColumnName = c, Replacements = new(replacements, StringComparer.Ordinal) }.Replacer()).ToList();
        foreach (var row in _rows)
            foreach (var replace in byColumn)
                replace(row);

        return this;
    }

    private static bool IsMissing(Dictionary<string, string> row, string column) =>
        !row.TryGetValue(column, out var value) || string.IsNullOrWhiteSpace(value);

    // The one value a column's gaps all take (Mean, Median, Mode, Constant), or null when the column has nothing to read it from.
    private string? FillValueFor(string column, FillMethod method, string? constantValue)
    {
        if (method == FillMethod.Constant)
            return constantValue;

        if (method == FillMethod.Mode)
        {
            return _rows
                .Where(r => !IsMissing(r, column))
                .Select(r => r[column])
                .GroupBy(v => v, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())   // OrderBy is stable: a tie keeps the value met first
                .Select(g => g.Key)
                .FirstOrDefault();
        }

        var numbers = _rows
            .Select(row => row.TryGetValue(column, out var v) ? v : string.Empty)
            .Where(v => !string.IsNullOrWhiteSpace(v) && NumberText.TryParse(v, out _))
            .Select(NumberText.Parse)
            .ToList();
        if (numbers.Count == 0)
            return null;

        return method == FillMethod.Mean
            ? NumberText.Format(numbers.Average())
            : NumberText.Format(CalculateMedian(numbers));
    }

    /// <summary>
    /// Parse DateTime column from string format. A cell that is not written so stays as it is.
    /// </summary>
    /// <param name="columnName">Column to parse</param>
    /// <param name="format">DateTime format (e.g., "yyyy-MM-dd HH:mm", "yyyy-MM-dd")</param>
    /// <param name="outputFormat">Output format (default: ISO 8601 "yyyy-MM-dd HH:mm:ss")</param>
    /// <param name="unread">Told how many cells were not read, when there are any.</param>
    /// <returns>DataPipeline for chaining</returns>
    public DataPipeline ParseDateTime(string columnName, string format, string outputFormat = "yyyy-MM-dd HH:mm:ss", Action<UnreadCells>? unread = null)
    {
        RefuseMissing([columnName], nameof(columnName));
        var notRead = new UnreadTally(columnName);
        foreach (var row in _rows)
        {
            if (row.TryGetValue(columnName, out var valueStr) && !string.IsNullOrWhiteSpace(valueStr))
            {
                if (DateText.TryParseExact(valueStr, format, out var dt))
                {
                    row[columnName] = DateText.Format(dt, outputFormat);
                }
                else
                {
                    notRead.Add(valueStr);
                }
            }
        }

        notRead.Tell(unread);
        return this;
    }

    /// <summary>
    /// Parse Korean time format (오전/오후 H:mm:ss) to DateTime. A cell that is not such a time gives an empty one.
    /// </summary>
    /// <param name="columnName">Source column with Korean time string</param>
    /// <param name="targetColumnName">Target column for parsed DateTime</param>
    /// <param name="baseDate">Base date to use (default: 2000-01-01)</param>
    /// <param name="unread">Told how many cells were not read, when there are any.</param>
    /// <returns>DataPipeline for chaining</returns>
    public DataPipeline ParseKoreanTime(
        string columnName,
        string targetColumnName,
        DateTime? baseDate = null,
        Action<UnreadCells>? unread = null)
    {
        RefuseMissing([columnName], nameof(columnName));
        var notRead = new UnreadTally(columnName);
        var baseDt = baseDate ?? new DateTime(2000, 1, 1);

        // Add target column if not exists
        if (!_columnNames.Contains(targetColumnName))
        {
            _columnNames.Add(targetColumnName);
        }

        foreach (var row in _rows)
        {
            if (row.TryGetValue(columnName, out var timeStr) && !string.IsNullOrWhiteSpace(timeStr))
            {
                var read = TryParseKoreanTime(timeStr.Trim(), baseDt, out var time);
                if (!read)
                    notRead.Add(timeStr);
                row[targetColumnName] = read ? DateText.Format(time) : string.Empty;
            }
            else
            {
                row[targetColumnName] = string.Empty;
            }
        }

        notRead.Tell(unread);
        return this;
    }

    /// <summary>Reads <c>오전 9:01:18</c>: the half of the day, then hours, minutes and seconds.</summary>
    private static bool TryParseKoreanTime(string text, DateTime day, out DateTime time)
    {
        time = default;
        var afternoon = text.StartsWith("오후", StringComparison.Ordinal);
        if (!afternoon && !text.StartsWith("오전", StringComparison.Ordinal))
            return false;

        var parts = text[2..].Split(':');
        var numbers = new int[3];
        if (parts.Length != 3)
            return false;
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }

        // A half day has no 13 o'clock, in the morning as little as in the afternoon.
        var (hour, minute, second) = (numbers[0], numbers[1], numbers[2]);
        if (hour > 12 || minute > 59 || second > 59)
            return false;
        // 12 in the morning is midnight, 12 in the afternoon is noon.
        hour = (hour == 12 ? 0 : hour) + (afternoon ? 12 : 0);

        time = day.Date.Add(new TimeSpan(hour, minute, second));
        return true;
    }

    /// <summary>
    /// Parse Excel numeric date to DateTime. A cell that is not a number, or one no date has, stays as it is.
    /// </summary>
    /// <param name="columnName">Column containing Excel numeric dates</param>
    /// <param name="outputFormat">Output format (default: "yyyy-MM-dd")</param>
    /// <param name="unread">Told how many cells were not read, when there are any.</param>
    /// <returns>DataPipeline for chaining</returns>
    public DataPipeline ParseExcelDate(string columnName, string outputFormat = "yyyy-MM-dd", Action<UnreadCells>? unread = null)
    {
        RefuseMissing([columnName], nameof(columnName));
        var notRead = new UnreadTally(columnName);
        var excelEpoch = new DateTime(1899, 12, 30); // Excel date origin
        // The days from it to the first date there is, and to the end of the last.
        var (first, end) = ((DateTime.MinValue - excelEpoch).TotalDays, (DateTime.MaxValue.Date - excelEpoch).TotalDays + 1);

        foreach (var row in _rows)
        {
            if (!row.TryGetValue(columnName, out var valueStr) || string.IsNullOrWhiteSpace(valueStr))
                continue;
            if (NumberText.TryParse(valueStr, out var excelDate) && excelDate >= first && excelDate < end)
                row[columnName] = DateText.Format(excelEpoch.AddDays(excelDate), outputFormat);
            else
                notRead.Add(valueStr);
        }

        notRead.Tell(unread);
        return this;
    }

    /// <summary>
    /// Extract date/time features from DateTime column. The features of a cell that is not a date are empty.
    /// </summary>
    /// <param name="columnName">DateTime column to extract from</param>
    /// <param name="features">Features to extract (flags)</param>
    /// <param name="removeOriginal">Remove original DateTime column, the cells that are not dates with it (default: false)</param>
    /// <param name="unread">Told how many cells were not read, when there are any.</param>
    /// <returns>DataPipeline for chaining</returns>
    /// <exception cref="ArgumentException">The table has a column of the name of one of the features.</exception>
    public DataPipeline ExtractDateFeatures(string columnName, DateFeatures features, bool removeOriginal = false, Action<UnreadCells>? unread = null)
    {
        RefuseMissing([columnName], nameof(columnName));
        var notRead = new UnreadTally(columnName);
        var newColumns = new List<string>();

        if (features.HasFlag(DateFeatures.Year)) newColumns.Add($"{columnName}_Year");
        if (features.HasFlag(DateFeatures.Month)) newColumns.Add($"{columnName}_Month");
        if (features.HasFlag(DateFeatures.Day)) newColumns.Add($"{columnName}_Day");
        if (features.HasFlag(DateFeatures.Hour)) newColumns.Add($"{columnName}_Hour");
        if (features.HasFlag(DateFeatures.Minute)) newColumns.Add($"{columnName}_Minute");
        if (features.HasFlag(DateFeatures.DayOfWeek)) newColumns.Add($"{columnName}_DayOfWeek");
        if (features.HasFlag(DateFeatures.DayOfYear)) newColumns.Add($"{columnName}_DayOfYear");
        if (features.HasFlag(DateFeatures.WeekOfYear)) newColumns.Add($"{columnName}_WeekOfYear");
        if (features.HasFlag(DateFeatures.Quarter)) newColumns.Add($"{columnName}_Quarter");

        RefuseTaken(newColumns, "Rename or remove that column first.", nameof(columnName));
        _columnNames.AddRange(newColumns);

        foreach (var row in _rows)
        {
            if (row.TryGetValue(columnName, out var valueStr) && DateText.TryParse(valueStr, out var dt))
            {
                if (features.HasFlag(DateFeatures.Year)) row[$"{columnName}_Year"] = dt.Year.ToString();
                if (features.HasFlag(DateFeatures.Month)) row[$"{columnName}_Month"] = dt.Month.ToString();
                if (features.HasFlag(DateFeatures.Day)) row[$"{columnName}_Day"] = dt.Day.ToString();
                if (features.HasFlag(DateFeatures.Hour)) row[$"{columnName}_Hour"] = dt.Hour.ToString();
                if (features.HasFlag(DateFeatures.Minute)) row[$"{columnName}_Minute"] = dt.Minute.ToString();
                if (features.HasFlag(DateFeatures.DayOfWeek)) row[$"{columnName}_DayOfWeek"] = ((int)dt.DayOfWeek).ToString();
                if (features.HasFlag(DateFeatures.DayOfYear)) row[$"{columnName}_DayOfYear"] = dt.DayOfYear.ToString();
                if (features.HasFlag(DateFeatures.Quarter)) row[$"{columnName}_Quarter"] = ((dt.Month - 1) / 3 + 1).ToString();

                if (features.HasFlag(DateFeatures.WeekOfYear))
                {
                    row[$"{columnName}_WeekOfYear"] = DateText.WeekOfYear(dt).ToString(CultureInfo.InvariantCulture);
                }
            }
            else if (!string.IsNullOrWhiteSpace(valueStr))
            {
                notRead.Add(valueStr);
            }
        }

        notRead.Tell(unread);

        if (removeOriginal)
        {
            RemoveColumns(columnName);
        }

        return this;
    }

    #endregion

    #region GroupBy Operations

    /// <summary>
    /// Group rows by specified key column for aggregation operations
    /// </summary>
    /// <param name="keyColumn">Column to group by</param>
    /// <returns>GroupedDataPipeline ready for aggregation</returns>
    /// <exception cref="ArgumentException">Thrown when keyColumn is empty or doesn't exist</exception>
    public GroupedDataPipeline GroupBy(string keyColumn)
    {
        if (string.IsNullOrWhiteSpace(keyColumn))
        {
            throw new ArgumentException("Key column cannot be empty", nameof(keyColumn));
        }

        if (!_columnNames.Contains(keyColumn))
        {
            throw new ArgumentException(
                $"Column '{keyColumn}' not found. Available columns: {string.Join(", ", _columnNames)}",
                nameof(keyColumn));
        }

        return new GroupedDataPipeline(_rows, _columnNames, keyColumn);
    }

    #endregion

    #region Join Operations

    /// <summary>
    /// Join two DataPipelines on specified key columns. The columns are the same whatever the rows hold: those of the left table, then
    /// those of the right one, where a name that is taken gets a number (<c>value_2</c>), as the <c>merge</c> command names them.
    /// </summary>
    /// <param name="right">DataPipeline to join with (right side)</param>
    /// <param name="leftKey">Key column name in left dataset (this pipeline)</param>
    /// <param name="rightKey">Key column name in right dataset</param>
    /// <param name="joinType">Type of join operation (Inner, Left, Right, Outer)</param>
    /// <param name="selectColumns">Columns to include from right dataset (null = all except key)</param>
    /// <param name="leftPrefix">Prefix to add to left column names (null = no prefix)</param>
    /// <param name="rightPrefix">Prefix to add to right column names (null = no prefix)</param>
    /// <returns>New DataPipeline with joined results</returns>
    /// <exception cref="ArgumentException">Thrown when key columns or selected columns don't exist</exception>
    public DataPipeline Join(
        DataPipeline right,
        string leftKey,
        string rightKey,
        JoinType joinType = JoinType.Inner,
        string[]? selectColumns = null,
        string? leftPrefix = null,
        string? rightPrefix = null)
    {
        // Validation
        if (!_columnNames.Contains(leftKey))
        {
            throw new ArgumentException(
                $"Left key '{leftKey}' not found. Available columns: {string.Join(", ", _columnNames)}",
                nameof(leftKey));
        }

        if (!right._columnNames.Contains(rightKey))
        {
            throw new ArgumentException(
                $"Right key '{rightKey}' not found. Available columns: {string.Join(", ", right._columnNames)}",
                nameof(rightKey));
        }

        var added = selectColumns?.Distinct().ToArray() ?? right._columnNames.Where(name => name != rightKey).ToArray();
        if (added.FirstOrDefault(name => !right._columnNames.Contains(name)) is { } missing)
        {
            throw new ArgumentException(
                $"Selected column '{missing}' not found. Available columns: {string.Join(", ", right._columnNames)}",
                nameof(selectColumns));
        }

        var leftNames = _columnNames.Select(name => leftPrefix + name).ToArray();
        var rightNames = JoinPlan.RightNames(
            leftNames.ToHashSet(StringComparer.Ordinal), added.Select(name => rightPrefix + name).ToArray());

        // A row of the joined table; a side with no row gives empty cells, and the key column holds the side there is.
        Dictionary<string, string> RowOf(Dictionary<string, string>? leftRow, Dictionary<string, string>? rightRow)
        {
            var joined = new Dictionary<string, string>(leftNames.Length + rightNames.Length);
            for (var i = 0; i < leftNames.Length; i++)
                joined[leftNames[i]] = leftRow?.GetValueOrDefault(_columnNames[i]) ?? string.Empty;
            if (leftRow is null && rightRow is not null)
                joined[leftPrefix + leftKey] = rightRow.GetValueOrDefault(rightKey) ?? string.Empty;
            for (var i = 0; i < rightNames.Length; i++)
                joined[rightNames[i]] = rightRow?.GetValueOrDefault(added[i]) ?? string.Empty;
            return joined;
        }

        // The right rows by key; a row with no key matches nothing.
        var rightLookup = new Dictionary<string, List<Dictionary<string, string>>>();
        foreach (var row in right._rows)
        {
            if (!row.TryGetValue(rightKey, out var key) || string.IsNullOrWhiteSpace(key))
                continue;
            if (!rightLookup.TryGetValue(key, out var sameKey))
                rightLookup[key] = sameKey = [];
            sameKey.Add(row);
        }

        var resultRows = new List<Dictionary<string, string>>();
        var matchedRightKeys = new HashSet<string>();
        foreach (var leftRow in _rows)
        {
            if (leftRow.TryGetValue(leftKey, out var key) && !string.IsNullOrWhiteSpace(key)
                && rightLookup.TryGetValue(key, out var matches))
            {
                matchedRightKeys.Add(key);
                resultRows.AddRange(matches.Select(rightRow => RowOf(leftRow, rightRow)));
            }
            else if (joinType is JoinType.Left or JoinType.Outer)
            {
                resultRows.Add(RowOf(leftRow, null));
            }
        }

        if (joinType is JoinType.Right or JoinType.Outer)
        {
            foreach (var (key, rightRows) in rightLookup)
            {
                if (!matchedRightKeys.Contains(key))
                    resultRows.AddRange(rightRows.Select(rightRow => RowOf(null, rightRow)));
            }
        }

        return new DataPipeline(resultRows, [.. leftNames, .. rightNames]);
    }

    #endregion

    #region Statistical Functions

    /// <summary>
    /// Calculate comprehensive statistics for a numeric column
    /// </summary>
    /// <param name="column">Column name to analyze</param>
    /// <returns>ColumnStatistics record with mean, std, min, max, quartiles, etc.</returns>
    /// <exception cref="ArgumentException">Thrown when column doesn't exist or has no valid numeric values</exception>
    public ColumnStatistics GetStatistics(string column)
    {
        if (!_columnNames.Contains(column))
        {
            throw new ArgumentException(
                $"Column '{column}' not found. Available columns: {string.Join(", ", _columnNames)}",
                nameof(column));
        }

        return ColumnStatistics.Of(column, GetColumnValues(column));
    }

    /// <summary>
    /// Normalize a numeric column using specified method
    /// </summary>
    /// <param name="column">Column name to normalize</param>
    /// <param name="method">Normalization method (ZScore, MinMax, or Robust)</param>
    /// <param name="outputColumn">Optional output column name (default: {column}_normalized, which must be free). A column named here is written over.</param>
    /// <returns>New DataPipeline with normalized column added</returns>
    /// <exception cref="ArgumentException">Thrown when column doesn't exist</exception>
    /// <exception cref="InvalidOperationException">Thrown when the range (MinMax) or the interquartile range (Robust) is zero. A column of one value has the z-score 0</exception>
    public DataPipeline Normalize(
        string column,
        NormalizationMethod method,
        string? outputColumn = null)
    {
        if (!_columnNames.Contains(column))
        {
            throw new ArgumentException(
                $"Column '{column}' not found. Available columns: {string.Join(", ", _columnNames)}",
                nameof(column));
        }

        var stats = GetStatistics(column);
        var outCol = outputColumn ?? $"{column}_normalized";
        if (outputColumn is null)
            RefuseTaken([outCol], "Name the output column.", nameof(outputColumn));

        // Validate normalization feasibility
        if (method == NormalizationMethod.MinMax && stats.Min == stats.Max)
        {
            throw new InvalidOperationException(
                $"Cannot apply Min-Max normalization: column '{column}' has constant values (min = max = {stats.Min})");
        }

        if (method == NormalizationMethod.Robust)
            SpreadOf(column);

        var zScore = ScaleOf(column, NormalizationMethod.ZScore, 0, 1);

        // Create normalized rows
        var newRows = new List<Dictionary<string, string>>();

        foreach (var row in _rows)
        {
            var newRow = new Dictionary<string, string>(row);

            if (row.TryGetValue(column, out var valueStr) &&
                !string.IsNullOrWhiteSpace(valueStr) &&
                NumberText.TryParse(valueStr, out var value))
            {
                var normalized = method switch
                {
                    NormalizationMethod.ZScore => zScore(value),
                    NormalizationMethod.MinMax => (value - stats.Min) / (stats.Max - stats.Min),
                    NormalizationMethod.Robust => (value - stats.Median) / stats.IQR,
                    _ => throw new NotImplementedException($"Normalization method {method} is not implemented")
                };

                newRow[outCol] = NumberText.Format(normalized);
            }
            else
            {
                // Preserve non-numeric/null values as empty
                newRow[outCol] = string.Empty;
            }

            newRows.Add(newRow);
        }

        return new DataPipeline(newRows, _columnNames.Contains(outCol) ? _columnNames : [.. _columnNames, outCol]);
    }

    /// <summary>
    /// Extract all values from a column (helper method)
    /// </summary>
    private IEnumerable<string> GetColumnValues(string column)
    {
        foreach (var row in _rows)
        {
            yield return row.TryGetValue(column, out var val) ? val : string.Empty;
        }
    }

    #endregion

    #region Explode Operations

    /// <summary>
    /// One row per element of list columns — cells holding a list as JSON text, as a Parquet or JSON
    /// list is read. The lists of one row are paired by position and must have the same length; the
    /// other columns are repeated on each row. An empty cell or empty list gives one row with the
    /// listed columns empty.
    /// </summary>
    /// <example>
    /// <code>
    /// // query=7, labels=[2,0], docs=["a","b"]  →  (7, 2, a) and (7, 0, b)
    /// pipeline.Explode("labels", "docs");
    /// </code>
    /// </example>
    public DataPipeline Explode(params string[] columns) =>
        new(ListColumns.Explode(_rows, _columnNames, columns), _columnNames);

    /// <summary>
    /// List columns of one length split into one column per position, in place: <c>features</c>
    /// holding <c>[0.5,1]</c> becomes <c>features.0</c> and <c>features.1</c>. An empty cell leaves
    /// its columns empty; a list of another length is refused.
    /// </summary>
    public DataPipeline SplitList(params string[] columns)
    {
        var (rows, headers) = ListColumns.SplitToColumns(_rows, _columnNames, columns);
        return new(rows, headers);
    }

    #endregion

    #region Unpivot Operations

    /// <summary>
    /// Unpivot (wide-to-long) transformation: converts multiple column groups into rows
    /// </summary>
    /// <param name="baseColumns">Columns to keep in every output row (repeated for each unpivoted row)</param>
    /// <param name="columnGroups">Groups of columns to unpivot together</param>
    /// <param name="indexColumn">Name for the index column in output (identifies which group)</param>
    /// <param name="valueColumns">Names for the value columns in output</param>
    /// <param name="skipEmptyRows">Skip rows where all value columns are empty (default: true)</param>
    /// <returns>New DataPipeline with unpivoted data</returns>
    /// <example>
    /// // Wide format: Date, Temp_1, Temp_2, Temp_3, Pressure_1, Pressure_2
    /// // Long format: Date, Sensor_ID, Temperature, Pressure
    /// pipeline.Unpivot(
    ///     baseColumns: new[] { "Date" },
    ///     columnGroups: new[] {
    ///         new UnpivotColumnGroup { Columns = new[] { "Temp_1", "Pressure_1" }, IndexValue = "1" },
    ///         new UnpivotColumnGroup { Columns = new[] { "Temp_2", "Pressure_2" }, IndexValue = "2" },
    ///         new UnpivotColumnGroup { Columns = new[] { "Temp_3", "Pressure_3" }, IndexValue = "3" }
    ///     },
    ///     indexColumn: "Sensor_ID",
    ///     valueColumns: new[] { "Temperature", "Pressure" }
    /// )
    /// </example>
    public DataPipeline Unpivot(
        string[] baseColumns,
        UnpivotColumnGroup[] columnGroups,
        string indexColumn,
        string[] valueColumns,
        bool skipEmptyRows = true)
    {
        // Validation
        if (columnGroups == null || columnGroups.Length == 0)
        {
            throw new ArgumentException("At least one column group must be specified", nameof(columnGroups));
        }

        if (valueColumns == null || valueColumns.Length == 0)
        {
            throw new ArgumentException("Value column names must be specified", nameof(valueColumns));
        }

        var firstGroupColumnCount = columnGroups[0].Columns.Length;
        if (columnGroups.Any(g => g.Columns.Length != firstGroupColumnCount))
        {
            throw new ArgumentException("All column groups must have the same number of columns", nameof(columnGroups));
        }

        if (valueColumns.Length != firstGroupColumnCount)
        {
            throw new ArgumentException(
                $"Number of value column names ({valueColumns.Length}) must match number of columns in each group ({firstGroupColumnCount})",
                nameof(valueColumns));
        }

        // Validate columns exist
        foreach (var baseCol in baseColumns)
        {
            if (!_columnNames.Contains(baseCol))
            {
                throw new ArgumentException($"Base column '{baseCol}' not found in data", nameof(baseColumns));
            }
        }

        foreach (var group in columnGroups)
        {
            foreach (var col in group.Columns)
            {
                if (!_columnNames.Contains(col))
                {
                    throw new ArgumentException($"Column '{col}' not found in data", nameof(columnGroups));
                }
            }
        }

        var repeated = Tasks.Unpivot.UnpivotOption.RepeatedNames(baseColumns, indexColumn, valueColumns).ToList();
        if (repeated.Count > 0)
        {
            throw new ArgumentException(
                $"The result would have two columns named '{repeated[0]}': the base, index and value columns need names of their own", nameof(valueColumns));
        }

        // Build output column names
        var outputColumnNames = new List<string>();
        outputColumnNames.AddRange(baseColumns);
        outputColumnNames.Add(indexColumn);
        outputColumnNames.AddRange(valueColumns);

        // Process each row
        var unpivotedRows = new List<Dictionary<string, string>>();

        foreach (var row in _rows)
        {
            for (int i = 0; i < columnGroups.Length; i++)
            {
                var group = columnGroups[i];
                var unpivotedRow = new Dictionary<string, string>();

                // Add base columns
                foreach (var baseCol in baseColumns)
                {
                    unpivotedRow[baseCol] = row.TryGetValue(baseCol, out var val) ? val : string.Empty;
                }

                // Add index column
                unpivotedRow[indexColumn] = group.IndexValue ?? (i + 1).ToString();

                // Add value columns
                for (int j = 0; j < group.Columns.Length; j++)
                {
                    var sourceCol = group.Columns[j];
                    var targetCol = valueColumns[j];
                    unpivotedRow[targetCol] = row.TryGetValue(sourceCol, out var val) ? val : string.Empty;
                }

                // Check if row should be skipped (all values empty)
                if (skipEmptyRows)
                {
                    var allEmpty = valueColumns.All(vc =>
                    {
                        var value = unpivotedRow.GetValueOrDefault(vc, string.Empty);
                        return string.IsNullOrWhiteSpace(value);
                    });

                    if (allEmpty)
                    {
                        continue;
                    }
                }

                unpivotedRows.Add(unpivotedRow);
            }
        }

        return new DataPipeline(unpivotedRows, outputColumnNames);
    }

    /// <summary>
    /// Simple unpivot for a single value column pattern (e.g., Temp_1, Temp_2, Temp_3 → Sensor_ID, Value)
    /// </summary>
    /// <param name="baseColumns">Columns to keep in every output row</param>
    /// <param name="unpivotColumns">Columns to unpivot (e.g., "Temp_1", "Temp_2", "Temp_3")</param>
    /// <param name="indexColumn">Name for the index column (default: "Index")</param>
    /// <param name="valueColumn">Name for the value column (default: "Value")</param>
    /// <param name="skipEmptyRows">Skip rows where value is empty (default: true)</param>
    /// <returns>New DataPipeline with unpivoted data</returns>
    public DataPipeline UnpivotSimple(
        string[] baseColumns,
        string[] unpivotColumns,
        string indexColumn = "Index",
        string valueColumn = "Value",
        bool skipEmptyRows = true)
    {
        var columnGroups = unpivotColumns
            .Select((col, i) => new UnpivotColumnGroup
            {
                Columns = new[] { col },
                IndexValue = (i + 1).ToString()
            })
            .ToArray();

        return Unpivot(baseColumns, columnGroups, indexColumn, new[] { valueColumn }, skipEmptyRows);
    }

    #endregion

    #region Window Operations

    /// <summary>
    /// Resample time-series data by grouping into time windows and aggregating
    /// </summary>
    /// <param name="timeColumn">Column containing DateTime values</param>
    /// <param name="window">Window size (e.g., "5T" = 5 minutes, "1H" = 1 hour, "1D" = 1 day)</param>
    /// <param name="method">Aggregation method (Mean, Min, Max, Sum, Count, Std)</param>
    /// <param name="targetColumns">Columns to aggregate (numeric columns only)</param>
    /// <param name="groupByColumns">The columns that say which series a row belongs to: each has its own windows, and they come first in the result. None for one series</param>
    /// <returns>New DataPipeline with aggregated rows</returns>
    public DataPipeline Resample(string timeColumn, string window, AggregationMethod method, string[] targetColumns, string[]? groupByColumns = null)
    {
        groupByColumns = [.. (groupByColumns ?? []).Distinct(StringComparer.Ordinal)];
        RefuseMissing(groupByColumns, nameof(groupByColumns));
        if (groupByColumns.FirstOrDefault(column => column == timeColumn || targetColumns.Contains(column)) is { } twice)
            throw new ArgumentException($"'{twice}' tells the series apart and cannot be the time or aggregated as well.", nameof(groupByColumns));
        targetColumns = [.. targetColumns.Distinct(StringComparer.Ordinal)];
        RefuseMissing([timeColumn], nameof(timeColumn));
        RefuseMissing(targetColumns, nameof(targetColumns));
        if (targetColumns.Contains(timeColumn))
            throw new ArgumentException($"'{timeColumn}' holds the start of the window in the result and cannot be aggregated as well.", nameof(targetColumns));

        // Parse window specification (e.g., "5T" = 5 minutes)
        if (!ResampleWindow.TryParse(window, out var windowSpan, out var windowError))
        {
            throw new ArgumentException(windowError, nameof(window));
        }

        // Group rows by series, in the order they first appear, and time window
        var seriesOf = new Dictionary<string, int>(StringComparer.Ordinal);
        var timeGroups = new Dictionary<(int Series, DateTime Start), List<Dictionary<string, string>>>();

        foreach (var row in _rows)
        {
            if (!row.TryGetValue(timeColumn, out var timeStr) || !DateText.TryParse(timeStr, out var dt))
            {
                continue; // A row with no readable time belongs to no window (WindowTask counts and reports them)
            }

            // Round down to window boundary
            var ticks = dt.Ticks / windowSpan.Ticks;
            var windowStart = new DateTime(ticks * windowSpan.Ticks);

            var key = RowKey.Of(groupByColumns.Select(column => row.GetValueOrDefault(column, string.Empty)));
            if (!seriesOf.TryGetValue(key, out var series))
                seriesOf.Add(key, series = seriesOf.Count);

            if (!timeGroups.TryGetValue((series, windowStart), out var members))
                timeGroups.Add((series, windowStart), members = []);

            members.Add(row);
        }

        // Aggregate each group
        var aggregatedRows = new List<Dictionary<string, string>>();

        foreach (var ((_, windowStart), groupRows) in timeGroups.OrderBy(kvp => kvp.Key))
        {
            var aggregatedRow = groupByColumns.ToDictionary(column => column, column => groupRows[0].GetValueOrDefault(column, string.Empty));
            aggregatedRow[timeColumn] = DateText.Format(windowStart);

            foreach (var col in targetColumns)
            {
                var values = groupRows
                    .Select(row => row.TryGetValue(col, out var v) ? v : string.Empty)
                    .Where(v => !string.IsNullOrWhiteSpace(v) && NumberText.TryParse(v, out _))
                    .Select(NumberText.Parse)
                    .ToList();

                if (values.Any())
                {
                    aggregatedRow[col] = NumberText.Format(CalculateAggregation(values, method));
                }
            }

            aggregatedRows.Add(aggregatedRow);
        }

        return new DataPipeline(aggregatedRows, [.. groupByColumns, timeColumn, .. targetColumns]);
    }

    /// <summary>
    /// Apply rolling window aggregation over rows, in the order they stand
    /// </summary>
    /// <param name="windowSize">Number of rows in the rolling window</param>
    /// <param name="method">Aggregation method (Mean, Min, Max, Sum, Count, Std)</param>
    /// <param name="targetColumns">Columns to aggregate (numeric columns only)</param>
    /// <param name="outputSuffix">Suffix to add to output column names (default: "_rolling")</param>
    /// <param name="groupByColumns">The columns that say which series a row belongs to: a window covers rows of its own only. None for one series</param>
    /// <param name="offset">How many rows before its row a window ends: 0 has the row itself in it, 1 leaves it out</param>
    /// <returns>DataPipeline with new rolling aggregation columns added</returns>
    /// <exception cref="ArgumentException">The window is empty, or the table has a column of the name of a new one.</exception>
    public DataPipeline Rolling(int windowSize, AggregationMethod method, string[] targetColumns, string? outputSuffix = "_rolling",
        string[]? groupByColumns = null, int offset = 0)
    {
        if (windowSize < 1)
        {
            throw new ArgumentException("Window size must be at least 1.", nameof(windowSize));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        groupByColumns ??= [];
        RefuseMissing(groupByColumns, nameof(groupByColumns));

        outputSuffix ??= "_rolling";

        targetColumns = [.. targetColumns.Distinct(StringComparer.Ordinal)];
        RefuseMissing(targetColumns, nameof(targetColumns));
        var newColumns = targetColumns.Select(col => $"{col}{outputSuffix}").ToList();
        RefuseTaken(newColumns, "Give another suffix.", nameof(outputSuffix));
        _columnNames.AddRange(newColumns);

        var windows = targetColumns.Zip(newColumns, (column, output) => new RollingWindow(column, output, windowSize, offset)).ToList();
        foreach (var row in _rows)
        {
            var group = RowKey.Of(groupByColumns.Select(column => row.GetValueOrDefault(column, string.Empty)));
            foreach (var window in windows)
                row[window.Output] = window.Next(group, row.GetValueOrDefault(window.Column), method);
        }

        return this;
    }

    #endregion

    #region Output Methods

    /// <summary>
    /// Get all values from a column
    /// </summary>
    public IEnumerable<string> GetColumn(string columnName)
    {
        return _rows.Select(row => row.TryGetValue(columnName, out var value) ? value : string.Empty);
    }

    /// <summary>
    /// Get immutable snapshot of current data
    /// </summary>
    public DataFrame ToDataFrame()
    {
        return new DataFrame(_rows, _columnNames);
    }

    /// <summary>
    /// Write to CSV file (only at the end of pipeline)
    /// </summary>
    public async Task ToCsvAsync(string path, bool hasHeader = true)
    {
        await using var writer = new StreamWriter(path);
        // A table with no column has no record to write — the file is empty. The CSV writer refuses a record of no
        // fields, so asking it for the (empty) header would throw instead of leaving the empty file the caller can name.
        if (_columnNames.Count == 0)
            return;

        await using var csv = CsvWriter.Create(writer, CsvUtils.WriterOptions());

        // Write header
        if (hasHeader)
        {
            foreach (var col in _columnNames)
            {
                csv.WriteField(col);
            }
            await csv.EndRecordAsync();
        }

        // Write rows
        foreach (var row in _rows)
        {
            foreach (var col in _columnNames)
            {
                csv.WriteField(row.TryGetValue(col, out var value) ? value : string.Empty);
            }
            await csv.EndRecordAsync();
        }
    }

    /// <summary>
    /// Write to Excel file (.xlsx)
    /// </summary>
    public async Task ToExcelAsync(string path, bool hasHeader = true, string sheetName = "Sheet1")
    {
        await ExcelUtils.WriteExcelFileAsync(path, _rows, _columnNames, hasHeader, sheetName);
    }

    /// <summary>
    /// Write to JSON file (array of objects)
    /// </summary>
    public async Task ToJsonAsync(string path, bool indented = true)
    {
        var jsonData = _rows.Select(row =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var col in _columnNames)
            {
                dict[col] = row.TryGetValue(col, out var value) ? value : null;
            }
            return dict;
        }).ToList();

        var options = new JsonSerializerOptions
        {
            WriteIndented = indented
        };

        var jsonString = JsonSerializer.Serialize(jsonData, options);
        await File.WriteAllTextAsync(path, jsonString);
    }

    /// <summary>
    /// Write to XML file (simple flat structure: root/row/column)
    /// </summary>
    public async Task ToXmlAsync(string path, string rootElement = "data", string rowElement = "row")
    {
        var root = new XElement(rootElement);

        foreach (var row in _rows)
        {
            var rowElem = new XElement(rowElement);
            foreach (var col in _columnNames)
            {
                var value = row.TryGetValue(col, out var v) ? v : string.Empty;
                rowElem.Add(new XElement(col, value));
            }
            root.Add(rowElem);
        }

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
        await using var writer = new StreamWriter(path);
        await writer.WriteAsync(doc.ToString());
    }

    #endregion

    #region Helper Methods

    // Most steps change the rows in place, so a pipeline made beside this one needs rows of its own.
    private static IEnumerable<Dictionary<string, string>> CopiesOf(IEnumerable<Dictionary<string, string>> rows) =>
        rows.Select(row => new Dictionary<string, string>(row));

    /// <summary>Counts the cells a step could not read, to say it once for the column.</summary>
    private sealed class UnreadTally(string column)
    {
        private int _count;
        private string _first = string.Empty;

        public void Add(string cell)
        {
            if (_count++ == 0)
                _first = cell;
        }

        public void Tell(Action<UnreadCells>? listener)
        {
            if (_count > 0)
                listener?.Invoke(new UnreadCells(column, _count, _first));
        }
    }

    /// <summary>Throws when the table does not have one of <paramref name="columns"/>. A table made of no rows has no columns to be known by.</summary>
    private void RefuseMissing(IEnumerable<string> columns, string parameter)
    {
        if (_columnNames.Count == 0 && _rows.Count == 0)
            return;
        var missing = columns.Where(column => !_columnNames.Contains(column)).Distinct(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException(
                $"Column {string.Join(", ", missing.Select(column => $"'{column}'"))} not found. Available columns: {string.Join(", ", _columnNames)}", parameter);
        }
    }

    /// <summary>Throws when a column about to be made has the name of one of the table's, which it would be written over.</summary>
    private void RefuseTaken(IEnumerable<string> made, string remedy, string parameter)
    {
        if (HeaderNames.Taken(made, _columnNames, remedy) is { } message)
            throw new ArgumentException(message, parameter);
    }

    private static double CalculateMedian(List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0
            ? (sorted[mid - 1] + sorted[mid]) / 2
            : sorted[mid];
    }


    // A window is the whole of what it describes, not a sample of it: its spread divides by n.
    private static double CalculateAggregation(List<double> values, AggregationMethod method) =>
        Aggregations.Compute(values, method, sample: false);

    #endregion
}

/// <summary>How <see cref="DataPipeline.FillMissing"/> fills a column's gaps.</summary>
public enum FillMethod
{
    /// <summary>The mean of the column's numeric values.</summary>
    Mean,

    /// <summary>The median of the column's numeric values.</summary>
    Median,

    /// <summary>The most frequent non-blank value, text or number; a tie takes the value met first.</summary>
    Mode,

    /// <summary>The nearest earlier non-blank value in row order; gaps before the first value stay empty.</summary>
    Forward,

    /// <summary>The nearest later non-blank value in row order; gaps after the last value stay empty.</summary>
    Backward,

    /// <summary>The text given as <c>constantValue</c>.</summary>
    Constant
}

/// <summary>The parts of a date or time <see cref="DataPipeline.ExtractDateFeatures"/> can write, one column each (<c>{column}_{Part}</c>); combine with <c>|</c>.</summary>
[Flags]
public enum DateFeatures
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Calendar year.</summary>
    Year = 1 << 0,           // 1

    /// <summary>Month, 1–12.</summary>
    Month = 1 << 1,          // 2

    /// <summary>Day of the month, 1–31.</summary>
    Day = 1 << 2,            // 4

    /// <summary>Hour, 0–23.</summary>
    Hour = 1 << 3,           // 8

    /// <summary>Minute, 0–59.</summary>
    Minute = 1 << 4,         // 16

    /// <summary>Day of the week, 0 (Sunday) to 6 (Saturday).</summary>
    DayOfWeek = 1 << 5,      // 32

    /// <summary>Day of the year, 1–366.</summary>
    DayOfYear = 1 << 6,      // 64

    /// <summary>Week of the year by the current culture's calendar, counting from the first day of the year, weeks starting on Monday.</summary>
    WeekOfYear = 1 << 7,     // 128

    /// <summary>Quarter, 1–4.</summary>
    Quarter = 1 << 8,        // 256

    /// <summary>Every part above.</summary>
    All = Year | Month | Day | Hour | Minute | DayOfWeek | DayOfYear | WeekOfYear | Quarter
}

/// <summary>
/// Represents a group of columns to unpivot together
/// </summary>
public class UnpivotColumnGroup
{
    /// <summary>
    /// List of column names that form a group (e.g., ["Temp_1", "Pressure_1"])
    /// </summary>
    public string[] Columns { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Optional index value for this group (e.g., "1" for sensor 1)
    /// If not specified, will use sequential numbering starting from 1
    /// </summary>
    public string? IndexValue { get; set; }
}

/// <summary>
/// Configuration for filename metadata extraction
/// </summary>
public class FilenameMetadataOptions
{
    /// <summary>
    /// Add source filename column (default: true)
    /// </summary>
    public bool AddSourceColumn { get; set; } = true;

    /// <summary>
    /// Name for source filename column (default: "SourceFile")
    /// </summary>
    public string SourceColumnName { get; set; } = "SourceFile";

    /// <summary>
    /// Extract date from filename using pattern (e.g., "yyyy.MM.dd", "yyyyMMdd")
    /// </summary>
    public string? DatePattern { get; set; }

    /// <summary>
    /// Name for extracted date column (default: "FileDate")
    /// </summary>
    public string DateColumnName { get; set; } = "FileDate";

    /// <summary>
    /// Custom regex patterns to extract metadata
    /// Key: output column name, Value: regex pattern with capture group
    /// Example: { "BatchId", @"batch[_-]?(\d+)" }
    /// </summary>
    public Dictionary<string, string>? CustomPatterns { get; set; }

    /// <summary>
    /// Preset pattern for common filename formats
    /// </summary>
    public FilenameMetadataPreset Preset { get; set; } = FilenameMetadataPreset.None;
}

/// <summary>
/// Preset patterns for common filename metadata formats
/// </summary>
public enum FilenameMetadataPreset
{
    /// <summary>
    /// No preset pattern
    /// </summary>
    None,

    /// <summary>
    /// Date pattern: yyyy.MM.dd or yyyy-MM-dd or yyyyMMdd
    /// Extracts: FileDate
    /// </summary>
    DateOnly,

    /// <summary>
    /// Sensor data pattern: sensor-yyyy.MM.dd.csv
    /// Extracts: FileDate
    /// </summary>
    SensorDate,

    /// <summary>
    /// Manufacturing pattern: batch_001_normal.csv
    /// Extracts: BatchId, Category
    /// </summary>
    Manufacturing,

    /// <summary>
    /// Category pattern: normal_data.csv, outlier_data.csv
    /// Extracts: Category (normal, outlier, train, test)
    /// </summary>
    Category
}
