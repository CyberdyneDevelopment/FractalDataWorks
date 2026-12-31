using System;
using Microsoft.Extensions.Logging;

namespace Fdw.MessageLogging;

/// <summary>A logger with an owner that writes to another logger, whose category its lines keep.</summary>
/// <typeparam name="TOwner">The class that logs.</typeparam>
/// <param name="inner">The logger the lines are written to.</param>
internal sealed class OwnedLogger<TOwner>(ILogger inner) : ILogger<TOwner>
{
    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => inner.BeginScope(state);

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        inner.Log(logLevel, eventId, state, exception, formatter);
}
