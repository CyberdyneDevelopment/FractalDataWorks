using Fdw.Services.DataTests.Runs;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>What a data test run host logged.</summary>
internal sealed class RunHostLog : ILogger<DataTestRunHost>
{
    private readonly ConcurrentQueue<string> _entries = new();

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => _entries.Enqueue(exception is null ? formatter(state, exception) : $"{formatter(state, exception)} {exception}");

    /// <inheritdoc/>
    public override string ToString() => _entries.IsEmpty ? "nothing" : string.Join(" | ", _entries);
}
