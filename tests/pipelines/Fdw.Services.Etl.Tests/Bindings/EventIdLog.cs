using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A logger of one category that keeps the event id of each line it is given, for a scenario that reads which coded lines were logged (FDW-9639).</summary>
/// <typeparam name="T">The category.</typeparam>
internal sealed class EventIdLog<T> : ILogger<T>
{
    private readonly List<int> _ids = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_ids)
        {
            _ids.Add(eventId.Id);
        }
    }

    /// <summary>Gets how many lines with an event id were logged.</summary>
    /// <param name="eventId">The event id.</param>
    /// <returns>The count.</returns>
    public int CountOf(int eventId)
    {
        lock (_ids)
        {
            return _ids.Count(id => id == eventId);
        }
    }
}
