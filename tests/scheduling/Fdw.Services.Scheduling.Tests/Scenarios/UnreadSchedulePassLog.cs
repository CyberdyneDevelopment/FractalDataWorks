using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>Keeps what the scheduler loop logs during a scenario (FDW-8360).</summary>
internal sealed class UnreadSchedulePassLog : ILogger
{
    private readonly object _gate = new();
    private readonly List<(EventId EventId, LogLevel Level, string Text)> _entries = [];

    public IReadOnlyList<(EventId EventId, LogLevel Level, string Text)> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_gate)
        {
            _entries.Add((eventId, logLevel, formatter(state, exception)));
        }
    }
}
