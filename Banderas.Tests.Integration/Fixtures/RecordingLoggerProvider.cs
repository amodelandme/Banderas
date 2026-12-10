using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Banderas.Tests.Integration.Fixtures;

/// <summary>One log entry as the API wrote it: level, category, formatted message and exception.</summary>
public sealed record LogEntry(
    LogLevel Level,
    string Category,
    string Message,
    Exception? Exception
);

/// <summary>Records every log entry, at every level. Register it as an <see cref="ILoggerProvider"/>.</summary>
public sealed class RecordingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    /// <summary>The single entry whose message contains <paramref name="fragment"/>.</summary>
    public LogEntry EntryContaining(string fragment) =>
        Entries
            .Where(e => e.Message.Contains(fragment, StringComparison.Ordinal))
            .ShouldHaveSingleItem();

    public ILogger CreateLogger(string categoryName) => new RecordingLogger(categoryName, Entries);

    public void Dispose() { }

    private sealed class RecordingLogger(string category, ConcurrentQueue<LogEntry> entries)
        : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) =>
            entries.Enqueue(
                new LogEntry(logLevel, category, formatter(state, exception), exception)
            );
    }
}
