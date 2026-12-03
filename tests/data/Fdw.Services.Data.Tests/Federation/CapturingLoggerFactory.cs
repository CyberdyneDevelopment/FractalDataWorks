using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Tests.Federation;

/// <summary>Keeps every line written through any logger it makes, at every level.</summary>
internal sealed class CapturingLoggerFactory : ILoggerFactory
{
    private readonly Capture _capture = new();

    /// <summary>Gets the lines written so far.</summary>
    public IReadOnlyCollection<string> Lines => _capture.Lines;

    public ILogger CreateLogger(string categoryName) => _capture;

    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException("This factory only keeps lines; it takes no provider.");

    public void Dispose()
    {
    }

    private sealed class Capture : ILogger
    {
        // Concurrent: a Federated read may pull its sources in parallel.
        public ConcurrentQueue<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Enqueue(formatter(state, exception));
    }
}
