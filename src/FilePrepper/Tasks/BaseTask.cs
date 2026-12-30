using CsvHelper;
using FilePrepper.Tasks.Merge;
using FilePrepper.Utils;
using Microsoft.Extensions.Logging;

namespace FilePrepper.Tasks;

public abstract class BaseTask<TOption> : ITask
    where TOption : class, ITaskOption
{
    protected readonly ILogger _logger;
    protected List<string> _originalHeaders = [];
    private int _inputColumnCount;
    private TaskContext _context = null!;

    /// <summary>What was read of each file: its columns once it is open, its rows once the end of it was reached.</summary>
    private readonly Dictionary<string, InputRead> _read = new(StringComparer.Ordinal);
    private OutputWritten? _written;

    protected TOption Options
    {
        get
        {
            if (_context == null)
            {
                throw new InvalidOperationException("Task context has not been initialized");
            }
            return _context.GetOptions<TOption>();
        }
    }

    ITaskOption ITask.Options => Options;

    public string Name => GetType().Name.Replace("Task", string.Empty);

    public TaskOutcome? Outcome => _context is null
        ? null
        : new TaskOutcome(
            [.. _context.GetAllInputPaths().Where(_read.ContainsKey).Select(path => _read[path])], _written, NamedColumns?.NotInTheInput ?? []);

    /// <summary>A file may be gone through more than once, and not to its end each time: what is known of its rows is kept.</summary>
    private void NoteRead(string path, IReadOnlyList<string> headers, long? rows) =>
        _read[path] = new InputRead(path, rows ?? _read.GetValueOrDefault(path)?.Rows, [.. headers]);

    protected BaseTask(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<bool> ExecuteAsync(TaskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _read.Clear();
        _written = null;

        try
        {
            // 검증 수행
            if (!ValidateTask(context, out var validationErrors))
            {
                var errorMessage = $"Validation errors in {Name} task: {string.Join(", ", validationErrors)}";

                // Thrown, the message reaches the caller, who reports it; logging it as well said it twice.
                if (!Options.IgnoreErrors)
                {
                    throw new ValidationException(errorMessage, ValidationExceptionErrorCode.General);
                }

                _logger.LogError(errorMessage);
                return false;
            }

            // 실행
            if (await TryWriteRowsAsReadAsync(context))
                return true;

            var records = ReadsRowsOnce(context.InputPath)
                ? await ReadAndProcessRowsOnceAsync(context.InputPath)
                : await ReadAndProcessWholeAsync(context);
            if (!OnlyReports)
                await PostProcessAndWriteAsync(records, context);
            return true;
        }
        catch (Exception ex) when (Options.IgnoreErrors)
        {
            _logger.LogWarning(ex, "Error ignored in {TaskName} task: {Message}", Name, ex.Message);
            return false;
        }
        // Any other exception reaches the caller as it is, with its own stack: the task used to log it here (with the stack)
        // and rethrow it with `throw ex`, which restarted the stack, and the caller logged it again.
    }

    private bool OnlyReports => Options is BaseOption { WritesOutput: false };

    protected virtual bool ValidateTask(TaskContext context, out string[] errors)
    {
        var errorList = new List<string>();

        // 옵션 검증만 수행
        errorList.AddRange(context.Options.Validate());

        // Task별 추가 검증
        errorList.AddRange(ValidateTaskSpecific(context));

        if (errorList.Count == 0)
        {
            errorList.AddRange(MissingRequiredColumns(context));
        }

        errors = [.. errorList];
        return !errors.Any();
    }

    protected virtual string[] ValidateTaskSpecific(TaskContext context)
    {
        return Array.Empty<string>();
    }

    protected List<string> GetFileHeaders(string inputPath)
    {
        if (DataFileFormats.FromPath(inputPath) != DataFileFormat.Csv)
        {
            // Only CSV has a header line to read on its own; every other format is read whole once,
            // here, and the read is kept for ReadAndPreProcessAsync.
            return [.. ReadInputAsync(inputPath).GetAwaiter().GetResult().headers];
        }

        using var reader = CsvUtils.CreateReader(inputPath, Options.Encoding);
        // Opened without a header so that skipping reads record by record; the first record left is the header.
        using var csv = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: false));

        for (int i = 0; i < Options.SkipRows; i++)
            csv.Read();

        return csv.Read() ? [.. CsvUtils.CurrentRecord(csv)] : [];
    }

    public bool Execute(TaskContext context)
    {
        return ExecuteAsync(context).GetAwaiter().GetResult();
    }

    /// <summary>
    /// True when the task, with the options it was given, can make its output from one pass over the rows
    /// (<see cref="ProcessRowsOnce"/>): the rows of a delimited file are then never held together, so memory follows the output
    /// and not the input. Every other input is read whole as before.
    /// </summary>
    protected virtual bool CanReadRowsOnce => false;

    /// <summary>
    /// The output records made from one pass over the rows, none only when there were no rows; called only when
    /// <see cref="CanReadRowsOnce"/>.
    /// </summary>
    protected virtual List<Dictionary<string, string>> ProcessRowsOnce(DelimitedRows rows) =>
        throw new NotSupportedException($"The {Name} task reads its input whole.");

    private bool ReadsRowsOnce(string? inputPath) =>
        CanReadRowsOnce && !string.IsNullOrEmpty(inputPath) && DataFileFormats.FromPath(inputPath) == DataFileFormat.Csv;

    /// <summary>
    /// For a task that can write its output while it reads, so that the table it makes is never held: does the whole of its work
    /// and returns true. The default does nothing and returns false, and the task is run on its records.
    /// </summary>
    protected virtual async Task<bool> TryWriteRowsAsReadAsync(TaskContext context)
    {
        if (!WorksRowByRow || DataFileFormats.FromPath(context.InputPath) != DataFileFormat.Csv)
            return false;

        _logger.LogInformation("Reading input file: {InputPath}", context.InputPath);
        var (headers, rows) = await OpenTableAsync(context.InputPath);
        _originalHeaders = [.. headers];
        _inputColumnCount = headers.Count;
        if (ColumnsDependOnTheRows && !rows.Any())
            throw ColumnsWithoutRows();

        var records = rows.Select(cells => Record(headers, cells));
        var work = PlanRows(headers, records);
        if (OnlyReports)
            return true;
        if (work.Headers.Count == 0)
            throw NoColumnsLeft(rows.Count());

        await WriteRowsAsync(context.OutputPath!, work.Headers, records.SelectMany(work.Make)
            .Select(record => work.Headers.Select(header => record.GetValueOrDefault(header, string.Empty)).ToArray()));
        work.Done?.Invoke();
        return true;
    }

    /// <summary>
    /// True for a task that makes its output rows from each input row in turn, holding no more of the others than it needs: it is
    /// written as <see cref="PlanRows"/>, and a delimited file then passes through it a row at a time instead of being held.
    /// </summary>
    protected virtual bool WorksRowByRow => false;

    /// <summary>What a task does with the rows of a table, for one that <see cref="WorksRowByRow"/>.</summary>
    /// <param name="headers">The columns of the input.</param>
    /// <param name="rows">The input, for a task that must look through it before it can begin (the categories of a column); each
    /// enumeration may read the file again.</param>
    protected virtual RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows) =>
        throw new NotSupportedException($"The {Name} task does not work row by row.");

    /// <param name="Headers">The columns of the output.</param>
    /// <param name="Make">The output rows of an input row, called once for each in the order of the rows.</param>
    /// <param name="Done">Called after the last row, to say what was done.</param>
    protected sealed record RowWork(
        IReadOnlyList<string> Headers, Func<Dictionary<string, string>, IEnumerable<Dictionary<string, string>>> Make, Action? Done = null)
    {
        /// <param name="headers">The columns of the output.</param>
        /// <param name="make">The output row of an input row, which it may change and return; null leaves the row out.</param>
        /// <param name="done">Called after the last row, to say what was done.</param>
        public RowWork(IReadOnlyList<string> headers, Func<Dictionary<string, string>, Dictionary<string, string>?> make, Action? done = null)
            : this(headers, record => make(record) is { } made ? [made] : Enumerable.Empty<Dictionary<string, string>>(), done)
        {
        }
    }

    private static Dictionary<string, string> Record(IReadOnlyList<string> headers, string[] cells)
    {
        var record = new Dictionary<string, string>(headers.Count);
        for (var i = 0; i < cells.Length; i++)
            record[headers[i]] = cells[i];
        return record;
    }

    /// <summary>
    /// The column names of a file and its rows as cells in their order. A delimited file is read as the rows are asked for, anew at
    /// each enumeration; another format is read whole, once.
    /// </summary>
    protected async Task<(IReadOnlyList<string> Headers, IEnumerable<string[]> Rows)> OpenTableAsync(string path)
    {
        if (DataFileFormats.FromPath(path) == DataFileFormat.Csv)
        {
            using var rows = OpenRows(path);
            NoteRead(path, rows.Headers, null);
            return (rows.Headers, RowsOf(path));
        }

        var (records, headers) = await ReadInputAsync(path);
        return (headers, records.Select(record =>
            headers.Select(header => record.GetValueOrDefault(header, string.Empty)).ToArray()));
    }

    private IEnumerable<string[]> RowsOf(string path)
    {
        using var rows = OpenRows(path);
        while (rows.Read())
            yield return rows.Row();
        NoteRead(path, rows.Headers, rows.RowsRead);
    }

    /// <summary>
    /// Writes rows as they come, beside the output and then in its place: a read that fails half way leaves the output as it was,
    /// and the output may be one of the files the rows are read from.
    /// </summary>
    protected async Task WriteRowsAsync(string outputPath, IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        _logger.LogInformation("Writing output file: {OutputPath}", outputPath);
        var unfinished = $"{outputPath}.{Guid.NewGuid():N}.tmp";
        var empty = new long[headers.Count];
        var count = 0L;
        try
        {
            await using (var writer = new StreamWriter(unfinished))
            await using (var csv = CsvWriter.Create(writer, CsvUtils.WriterOptions()))
            {
                if (Options.HasHeader)
                    WriteRow(headers);
                foreach (var row in rows)
                {
                    WriteRow(row);
                    count++;
                    for (var i = 0; i < empty.Length && i < row.Length; i++)
                    {
                        if (string.IsNullOrWhiteSpace(row[i]))
                            empty[i]++;
                    }
                }

                void WriteRow(IReadOnlyList<string> cells)
                {
                    foreach (var cell in cells)
                        csv.WriteField(cell);
                    csv.EndRecord();
                }
            }

            File.Move(unfinished, outputPath, overwrite: true);
            _written = new OutputWritten(outputPath, count, [.. headers.Select((header, i) => new ColumnWritten(header, empty[i]))]);
        }
        finally
        {
            File.Delete(unfinished);
        }
    }

    private DelimitedRows OpenRows(string path) =>
        DelimitedRows.Open(path, Options.Encoding, Options.SkipRows, Options.HasHeader);

    private async Task<List<Dictionary<string, string>>> ReadAndProcessRowsOnceAsync(string path)
    {
        _logger.LogInformation("Reading input file: {InputPath}", path);
        using var rows = OpenRows(path);
        _originalHeaders = [.. rows.Headers];
        _inputColumnCount = _originalHeaders.Count;

        NoteRead(path, rows.Headers, null);
        var made = ProcessRowsOnce(rows);
        if (rows.AtTheEnd)
            NoteRead(path, rows.Headers, rows.RowsRead);
        return made.Count == 0 && Options.HasHeader ? await ProcessAnInputWithoutRowsAsync() : made;
    }

    private async Task<List<Dictionary<string, string>>> ReadAndProcessWholeAsync(TaskContext context)
    {
        var records = await ReadAndPreProcessAsync(context);
        return records.Count == 0 && Options.HasHeader && _originalHeaders.Count > 0
            ? await ProcessAnInputWithoutRowsAsync()
            : await ProcessRecordsAsync(records);
    }

    private async Task<List<Dictionary<string, string>>> ReadAndPreProcessAsync(TaskContext context)
    {
        _logger.LogInformation("Reading input file: {InputPath}", context.InputPath);

        var (records, headers) = await ReadInputAsync(context.InputPath);

        _originalHeaders = headers;
        _inputColumnCount = headers.Count;
        return await PreProcessRecordsAsync(records);
    }

    private readonly Dictionary<string, Task<(List<Dictionary<string, string>> records, List<string> headers)>> _reads =
        new(StringComparer.Ordinal);

    /// <summary>
    /// A file read by its format — the one place a task decides how to read an input, so validation
    /// and processing see the same columns. Each path is read at most once per task.
    /// </summary>
    protected Task<(List<Dictionary<string, string>> records, List<string> headers)> ReadInputAsync(string path)
    {
        if (_reads.TryGetValue(path, out var cached))
            return cached;

        var read = DataFileFormats.FromPath(path) switch
        {
            DataFileFormat.Excel => ReadExcelFileAsync(path),
            DataFileFormat.Parquet => ParquetUtils.ReadParquetFileAsync(path),
            DataFileFormat.Json => JsonUtils.ReadJsonFileAsync(path, Options.JsonRecordPath),
            DataFileFormat.SvmLight => SvmLightUtils.ReadSvmLightFileAsync(path),
            _ => ReadCsvFileAsync(path)
        };
        var checkedRead = NotedAsync(path, RefuseUnreadableColumnsAsync(path, read));
        _reads[path] = checkedRead;
        return checkedRead;
    }

    /// <summary>The counts are taken as the file is read: a task changes the rows and the columns it is given.</summary>
    private async Task<(List<Dictionary<string, string>> records, List<string> headers)> NotedAsync(
        string path, Task<(List<Dictionary<string, string>> records, List<string> headers)> read)
    {
        var result = await read;
        NoteRead(path, result.headers, result.records.Count);
        return result;
    }

    private static async Task<(List<Dictionary<string, string>> records, List<string> headers)> RefuseUnreadableColumnsAsync(
        string path, Task<(List<Dictionary<string, string>> records, List<string> headers)> read)
    {
        var result = await read;
        HeaderNames.RefuseNone(result.headers, path);
        TextForms.Canonicalize(result.records, result.headers);
        HeaderNames.RefuseRepeated(result.headers, path);
        return result;
    }

    /// <summary>
    /// The columns of the output as the task makes them when the input has no rows. The output header is read off the first
    /// record, so a table with no rows used to come out with the <i>input's</i> header whatever the task did to the columns
    /// (<c>add-columns</c> without its new column, <c>aggregate</c> without its group and total, <c>unpivot</c> as wide as it came).
    /// </summary>
    private IReadOnlyList<string>? _headersWithoutRows;

    /// <summary>
    /// True when the task decides its output columns from the values in the rows (the categories of a column, the length of a
    /// list): with no rows there is nothing to decide from, and the task refuses instead of guessing a schema.
    /// </summary>
    protected virtual bool ColumnsDependOnTheRows => false;

    /// <summary>
    /// The columns of the output when the options alone decide them and a task can say so without seeing a row (it is also what
    /// an output that came out with no rows is headed with). The default is none: the task is then run on a probe row, see
    /// <see cref="ProcessAnInputWithoutRowsAsync"/>. Where a task declares its columns it keeps a test that the declaration and
    /// its rows agree.
    /// </summary>
    protected virtual IReadOnlyList<string>? DeclaredOutputHeaders() => null;

    /// <summary>
    /// What a probe row holds in every cell, in the order tried: a task that reads a number or a date out of a cell makes its new
    /// columns only for a cell it can read, so one fill alone gives a schema with the numeric columns missing, or the date ones.
    /// </summary>
    private static readonly string[] ProbeFills = ["", "0", "2001-01-01 00:00:00"];

    /// <summary>
    /// Runs the task on a single row of each fill and takes the widest header it made, then drops the rows: the task's own code
    /// decides the schema (a per-task description of it would be a second place to drift). A task that makes no row of a probe
    /// (it filters it out, or needs two rows) or cannot take one is run on the empty input as before, and the output is headed as
    /// the input was unless the task declares its columns.
    /// </summary>
    private async Task<List<Dictionary<string, string>>> ProcessAnInputWithoutRowsAsync()
    {
        if (ColumnsDependOnTheRows)
        {
            throw ColumnsWithoutRows();
        }

        var headersRead = _originalHeaders.ToList();
        var declared = DeclaredOutputHeaders();
        if (declared is not null)
        {
            _headersWithoutRows = declared;
            return await ProcessRecordsAsync([]);
        }

        string? bestFill = null;
        List<string>? best = null;
        foreach (var fill in ProbeFills)
        {
            _originalHeaders = headersRead.ToList();
            try
            {
                var made = await ProcessRecordsAsync([ProbeRow(headersRead, fill)]);
                var columns = made.FirstOrDefault()?.Keys.ToList();
                if (columns is not null && (best is null || columns.Count > best.Count))
                {
                    best = columns;
                    bestFill = fill;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "The {TaskName} task cannot take a probe row of '{Fill}'", Name, fill);
            }
        }

        _originalHeaders = headersRead.ToList();
        if (best is null)
        {
            _headersWithoutRows = null;
            return await ProcessRecordsAsync([]);
        }

        // The probe that made the widest header runs once more, so the state the task keeps is that probe's and no other's.
        await ProcessRecordsAsync([ProbeRow(headersRead, bestFill!)]);
        _headersWithoutRows = best;
        return [];
    }

    private InvalidDataException ColumnsWithoutRows() =>
        new($"The {Name} task decides its columns from the values in the rows, and the input has no rows.");

    private static Dictionary<string, string> ProbeRow(IEnumerable<string> headers, string fill) =>
        headers.Distinct(StringComparer.Ordinal).ToDictionary(header => header, _ => fill, StringComparer.Ordinal);

    /// <summary>The output records of a table that is held whole. A task that <see cref="WorksRowByRow"/> has it from its plan.</summary>
    protected virtual Task<List<Dictionary<string, string>>> ProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        var work = PlanRows(_originalHeaders, records);
        var made = records.SelectMany(work.Make).ToList();
        work.Done?.Invoke();
        if (made.Count == 0)
            _headersWithoutRows = work.Headers;
        return Task.FromResult(made);
    }

    protected virtual Task<List<Dictionary<string, string>>> PreProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        return Task.FromResult(records);
    }

    protected virtual Task<List<Dictionary<string, string>>> PostProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        return Task.FromResult(records);
    }

    /// <summary>
    /// The columns the task acts on, which the input must have: a name that is not a column of the input is a validation
    /// error before anything is read or written. The default is the target columns of a <see cref="BaseColumnOption"/>;
    /// a task whose columns are named elsewhere overrides it, and a task that tolerates absent columns (or creates its
    /// own) returns none and says what it did not find with <see cref="WarnOfNamesNotInTheInput"/>.
    /// </summary>
    /// <remarks>
    /// Nothing called this: nine tasks overrode it and one commented that "column existence will be validated by
    /// GetRequiredColumns", while thirteen commands succeeded on a column that was not there, having done nothing to it.
    /// </remarks>
    protected virtual IEnumerable<string> GetRequiredColumns() =>
        Options is BaseColumnOption columnOption ? columnOption.TargetColumns : Array.Empty<string>();

    /// <summary>
    /// True for a task whose columns are a plain list of names: an entry of it may be a pattern (<see cref="ColumnSelector"/>), and the task
    /// reads the list with <see cref="ColumnsNamed"/>. In any other task a pattern is a name like any other, and is not found.
    /// </summary>
    protected virtual bool TakesColumnPatterns => false;

    /// <summary>The columns of the input that the names and patterns of a list reach; for use once the input was read.</summary>
    protected IReadOnlyList<string> ColumnsNamed(IEnumerable<string>? entries) => ColumnSelector.Select(entries ?? [], _originalHeaders);

    private string[] MissingRequiredColumns(TaskContext context)
    {
        var required = GetRequiredColumns()
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (required.Count == 0 || string.IsNullOrEmpty(context.InputPath))
            return [];

        var headers = ColumnsOf(context.InputPath);
        var missing = TakesColumnPatterns
            ? ColumnSelector.Unmatched(required, headers)
            : [.. required.Where(column => !headers.Contains(column, StringComparer.Ordinal))];
        if (missing.Count == 0)
            return [];

        var shown = string.Join(", ", headers.Take(20)) + (headers.Count > 20 ? $", ... ({headers.Count} in all)" : string.Empty);
        return [.. missing.Select(column => TakesColumnPatterns && ColumnSelector.IsPattern(column)
            ? $"No column of the input file matches '{column}' (columns: {shown})"
            : $"Column '{column}' not found in the input file (columns: {shown})")];
    }

    private IReadOnlyList<string> ColumnsOf(string path)
    {
        if (DataFileFormats.FromPath(path) == DataFileFormat.Csv)
        {
            using var rows = OpenRows(path);
            return rows.Headers;
        }

        // The read is kept (one per path), so the task's own read afterwards is this one.
        return ReadInputAsync(path).GetAwaiter().GetResult().headers;
    }

    /// <summary>
    /// For a task that tolerates names that are not columns of the input: what it did with the names it was given, set by
    /// <see cref="WarnOfNamesNotInTheInput"/> when the task runs; <c>null</c> before that, and for every other task.
    /// </summary>
    public NamedColumnsOutcome? NamedColumns { get; private set; }

    /// <summary>
    /// For a task that tolerates names that are not columns of the input: log the ones that matched nothing, so a mistyped
    /// name is not a silent no-op. Call it from <c>ProcessRecordsAsync</c>, before the task changes <c>_originalHeaders</c>.
    /// </summary>
    /// <param name="names">The names the task was given.</param>
    /// <param name="consequence">What follows for a name that matched nothing.</param>
    /// <param name="foundOtherwise">Columns the task acts on that were not named but found by what they hold.</param>
    protected void WarnOfNamesNotInTheInput(IEnumerable<string> names, string consequence, IEnumerable<string>? foundOtherwise = null)
    {
        var named = names.Distinct(StringComparer.Ordinal).ToList();
        var absent = TakesColumnPatterns
            ? ColumnSelector.Unmatched(named, _originalHeaders)
            : [.. named.Where(name => !_originalHeaders.Contains(name, StringComparer.Ordinal))];
        NamedColumns = new NamedColumnsOutcome(_originalHeaders.Count,
            [.. (TakesColumnPatterns ? ColumnsNamed(named) : named.Where(name => _originalHeaders.Contains(name, StringComparer.Ordinal)))
                .Union(foundOtherwise ?? [], StringComparer.Ordinal)], absent);
        if (absent.Count > 0)
        {
            _logger.LogWarning("Not a column of the input: {Names} ({Consequence}). Columns: {Columns}",
                string.Join(", ", absent), consequence, string.Join(", ", _originalHeaders.Take(20)));
        }
    }

    protected virtual async Task<(List<Dictionary<string, string>> records, List<string> headers)> ReadExcelFileAsync(string path)
    {
        _logger.LogInformation("Reading Excel file: {Path}", path);
        var (records, headers) = await ExcelUtils.ReadExcelFileAsync(path, Options.HasHeader);
        _logger.LogInformation("Finished reading Excel file {Path}. Read {Count} records", path, records.Count);
        return (records, headers);
    }

    protected virtual async Task<(List<Dictionary<string, string>> records, List<string> headers)> ReadCsvFileAsync(string path)
    {
        using var reader = CsvUtils.CreateReader(path, Options.Encoding);
        // Read record by record: the first one is taken as the header below, or as data when there is none.
        using var parser = CsvReader.Create(reader, CsvUtils.ReaderOptions(hasHeader: false, DataFileFormats.DelimiterFor(path)));

        // Skip rows before header
        for (int i = 0; i < Options.SkipRows; i++)
            await parser.ReadAsync();

        var records = new List<Dictionary<string, string>>();
        var headers = new List<string>();

        // Read first row
        if (await parser.ReadAsync())
        {
            var firstRow = CsvUtils.CurrentRecord(parser);
            var fieldCount = firstRow.Length;

            if (Options.HasHeader)
            {
                // Use actual headers from the file
                headers.AddRange(firstRow!);
            }
            else
            {
                // Use numeric indices as headers
                headers.AddRange(Enumerable.Range(0, fieldCount).Select(i => i.ToString()));

                // Add first row as data when HasHeader is false
                var record = new Dictionary<string, string>();
                for (int i = 0; i < fieldCount; i++)
                {
                    record[headers[i]] = firstRow[i];
                }
                records.Add(record);
            }

            _logger.LogDebug("Using headers: {Headers}", string.Join(", ", headers));
        }

        // Read remaining records
        while (await parser.ReadAsync())
        {
            var record = new Dictionary<string, string>();
            for (int i = 0; i < parser.FieldCount && i < headers.Count; i++)
            {
                record[headers[i]] = parser.GetString(i);
            }
            records.Add(record);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug("Added row: {Row}", string.Join(", ", record.Values));
        }

        _logger.LogInformation("Finished reading file {Path}. Read {Count} records", path, records.Count);
        return (records, headers);
    }

    protected virtual async Task WriteOutputAsync(
    string outputPath,
    IEnumerable<string> headers,
    IEnumerable<Dictionary<string, string>> records)
    {
        var finalHeaders = headers.Any() ? headers : _originalHeaders;

        await using var writer = new StreamWriter(outputPath);
        await using var csv = CsvWriter.Create(writer, CsvUtils.WriterOptions());

        // HasHeader가 true일 때만 헤더 작성
        if (Options.HasHeader)
        {
            foreach (var header in finalHeaders)
            {
                csv.WriteField(header);
            }
            csv.EndRecord();
        }

        // 데이터 작성
        foreach (var record in records)
        {
            foreach (var header in finalHeaders)
            {
                csv.WriteField(record.GetValueOrDefault(header, string.Empty));
            }
            csv.EndRecord();
        }
    }

    /// <summary>
    /// A table that had columns and now has none has nothing to write: the writer would fall back to the
    /// input's headers over blank cells (rows present) or to a placeholder (no rows), and the task would report
    /// success. An input with no columns at all is refused where it is read (<see cref="HeaderNames.RefuseNone"/>).
    /// </summary>
    private void RefuseAnEmptiedTable(List<Dictionary<string, string>> records, IEnumerable<string> headers)
    {
        var columnsLeft = records.Count > 0 || _headersWithoutRows is not null ? headers.Count() : _originalHeaders.Count;
        if (columnsLeft == 0)
        {
            throw NoColumnsLeft(records.Count);
        }
    }

    private InvalidOperationException NoColumnsLeft(int rowsRead) =>
        new($"The {Name} task left no columns, so there is nothing to write ({_inputColumnCount} column(s) and {rowsRead} row(s) were read).");

    /// <summary>
    /// Every column any row has, in the order they first appear. The header used to be the first row's keys alone, so a column
    /// the first row did not get (a date it could not read, a value it lacked) was dropped from the whole output while the rows
    /// that did have it were written without it.
    /// </summary>
    private static List<string> ColumnsOfTheRows(List<Dictionary<string, string>> records)
    {
        var columns = new List<string>(records[0].Keys);
        var seen = new HashSet<string>(columns, StringComparer.Ordinal);
        for (var i = 1; i < records.Count; i++)
        {
            foreach (var key in records[i].Keys)
            {
                if (seen.Add(key))
                    columns.Add(key);
            }
        }

        return columns;
    }

    private async Task PostProcessAndWriteAsync(
        List<Dictionary<string, string>> records,
        TaskContext context)
    {
        records = await PostProcessRecordsAsync(records);
        _logger.LogInformation("Writing output file: {OutputPath}", context.OutputPath);

        if (records.Count == 0)
            _headersWithoutRows ??= DeclaredOutputHeaders();

        IEnumerable<string> headers = records.Count > 0 ? ColumnsOfTheRows(records) : _headersWithoutRows ?? Enumerable.Empty<string>();
        RefuseAnEmptiedTable(records, headers);
        await WriteOutputAsync(context.OutputPath!, headers, records);

        var columns = headers.Any() ? headers : _originalHeaders;
        _written = new OutputWritten(context.OutputPath!, records.Count, [.. columns.Select(column =>
            new ColumnWritten(column, records.LongCount(record => string.IsNullOrWhiteSpace(record.GetValueOrDefault(column)))))]);

        _logger.LogInformation("Task completed successfully");
    }
}