using Microsoft.Extensions.Logging;

namespace Fdw.MessageLogging.Generators.Tests;

/// <summary>Keeps every line written through it, with the category of its logger.</summary>
internal sealed class RecordingLoggerFactory : ILoggerFactory
{
    /// <summary>The lines, in the order they were written.</summary>
    public List<RecordedLine> Lines { get; } = [];

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new RecordingLogger(categoryName, Lines);

    /// <inheritdoc/>
    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException("This factory writes to its own list.");

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private sealed class RecordingLogger(string category, List<RecordedLine> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Add(new RecordedLine(category, eventId.Id, logLevel, formatter(state, exception)));
    }
}
