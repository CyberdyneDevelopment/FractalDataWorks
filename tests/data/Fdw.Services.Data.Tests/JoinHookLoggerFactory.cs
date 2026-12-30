using System;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A logger factory that runs an action, on the logging call's thread, for each call that joins a read already in flight.
/// </summary>
internal sealed class JoinHookLoggerFactory(Action joined) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => new Hook(joined);

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }

    private sealed class Hook(Action joined) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).Contains("joined the read already in flight", StringComparison.Ordinal))
                joined();
        }
    }
}
