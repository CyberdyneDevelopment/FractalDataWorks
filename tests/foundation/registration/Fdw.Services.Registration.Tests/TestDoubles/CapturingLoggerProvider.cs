using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Registration.Tests.TestDoubles;

/// <summary>
/// An <see cref="ILoggerProvider"/> that keeps every message it is given, so a test can read what a phase logged.
/// </summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    /// <summary>Gets every message logged through this provider, in order.</summary>
    public IReadOnlyCollection<string> Messages => _messages;

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly ConcurrentQueue<string> _sink;

        public CapturingLogger(ConcurrentQueue<string> sink) => _sink = sink;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            _sink.Enqueue($"{logLevel}|{eventId.Id}|{formatter(state, exception)}");
        }
    }
}
