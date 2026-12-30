using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The lines the reporter of ExecutionFlowReports.feature logged: each one's event id, level and text (FDW-9639).</summary>
internal sealed class FlowReportLog : ILogger
{
    private readonly List<(int EventId, LogLevel Level, string Text)> _lines = [];

    /// <summary>Gets the lines logged so far.</summary>
    public IReadOnlyList<(int EventId, LogLevel Level, string Text)> Lines
    {
        get
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_lines)
        {
            _lines.Add((eventId.Id, logLevel, formatter(state, exception)));
        }
    }

    /// <summary>Gets the lines logged with an event id.</summary>
    /// <param name="eventId">The event id.</param>
    /// <returns>Those lines.</returns>
    public IReadOnlyList<(int EventId, LogLevel Level, string Text)> Of(int eventId) => [.. Lines.Where(line => line.EventId == eventId)];
}
