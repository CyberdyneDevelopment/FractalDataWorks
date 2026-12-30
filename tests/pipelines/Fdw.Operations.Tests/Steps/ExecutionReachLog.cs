using System;
using System.Collections.Generic;
using Fdw.Operations.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Tests.Steps;

/// <summary>Keeps the lines the execution reach writes to the log, so a scenario reads what an operator would (FDW-8429).</summary>
internal sealed class ExecutionReachLog : ILogger<ExecutionTenantScopes>
{
    /// <summary>Gets the lines written, in order.</summary>
    public List<string> Lines { get; } = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Lines.Add(formatter(state, exception));
}
