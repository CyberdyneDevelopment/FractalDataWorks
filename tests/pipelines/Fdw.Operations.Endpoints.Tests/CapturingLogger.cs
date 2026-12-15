using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Tests;

/// <summary>A logger that keeps what is written to it, for a test that asserts a refusal was logged where it was made: the event, its name and the level.</summary>
internal sealed class CapturingLogger : ILogger
{
    /// <summary>Gets what was logged, in order.</summary>
    public List<(LogLevel Level, EventId Event, string Message)> Entries { get; } = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, eventId, formatter(state, exception)));
}
