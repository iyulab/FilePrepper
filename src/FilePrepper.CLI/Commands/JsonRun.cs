using System.Text.Json;
using FilePrepper.Tasks;
using Microsoft.Extensions.Logging;

namespace FilePrepper.CLI.Commands;

/// <summary>
/// What <c>--json</c> writes in place of everything a command says: one document, the same for every command and for a run that failed,
/// with what was read, what was written, and what was warned of.
/// </summary>
internal sealed class JsonRun(string command)
{
    /// <summary>A task may warn once for each cell it cannot read: warnings of one kind are one entry, with their number and the first few.</summary>
    private const int MessagesKept = 10;
    private const int KindsKept = 100;

    // The default encoder writes ASCII alone, so a column's name survives whatever code page the console has.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly object _lock = new();
    private readonly List<Warning> _warnings = [];
    private readonly Dictionary<string, Warning> _byKind = new(StringComparer.Ordinal);
    private readonly List<string> _errors = [];

    private sealed class Warning
    {
        public long Count { get; set; }
        public List<string> Messages { get; } = [];
    }

    public ITask? Task { get; set; }

    /// <summary>The columns a report-only run found.</summary>
    public ColumnReport? Report { get; set; }

    public void Warn(string kind, string message)
    {
        lock (_lock)
        {
            if (!_byKind.TryGetValue(kind, out var warning))
            {
                if (_warnings.Count < KindsKept)
                    _warnings.Add(_byKind[kind] = warning = new Warning());
                else
                    warning = _warnings[^1];
            }

            warning.Count++;
            if (warning.Messages.Count < MessagesKept && !warning.Messages.Contains(message))
                warning.Messages.Add(message);
        }
    }

    public void Fail(string message)
    {
        lock (_lock)
        {
            if (!_errors.Contains(message))
                _errors.Add(message);
        }
    }

    public string Document(int exitCode)
    {
        var outcome = Task?.Outcome;
        return JsonSerializer.Serialize(new
        {
            command,
            succeeded = exitCode == ExitCodes.Success,
            exitCode,
            inputs = outcome?.Inputs ?? [],
            outcome?.Output,
            columnsAdded = outcome?.ColumnsAdded ?? [],
            columnsRemoved = outcome?.ColumnsRemoved ?? [],
            namesNotInTheInput = outcome?.NamesNotInTheInput ?? [],
            report = Report,
            warnings = _warnings,
            errors = _errors,
        }, Json);
    }
}

/// <summary>Passes a command's tasks their loggers, and tells the command's JSON run, when there is one, of what they warn.</summary>
internal sealed class ListeningLoggerFactory(ILoggerFactory inner, Func<JsonRun?> run) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => new Listening(inner.CreateLogger(categoryName), run);

    public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

    /// <summary>The factory it listens to belongs to the program.</summary>
    public void Dispose()
    {
    }

    private sealed class Listening(ILogger inner, Func<JsonRun?> run) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

        public bool IsEnabled(LogLevel level) => inner.IsEnabled(level) || (run() is not null && level >= LogLevel.Warning);

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (inner.IsEnabled(level))
                inner.Log(level, id, state, exception, formatter);
            if (run() is not { } told || level < LogLevel.Warning)
                return;

            var message = formatter(state, exception);
            if (level >= LogLevel.Error)
                told.Fail(message);
            else
                told.Warn((state as IReadOnlyList<KeyValuePair<string, object?>>)?.LastOrDefault(pair => pair.Key == "{OriginalFormat}").Value as string ?? message, message);
        }
    }
}
