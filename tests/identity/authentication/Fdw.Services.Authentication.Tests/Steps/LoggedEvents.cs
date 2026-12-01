using System;
using System.Collections.Generic;
using Fdw.Services.Authentication.Validation;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>The numbers of the messages the API key handler logged in one scenario.</summary>
internal sealed class LoggedEvents : ILogger<ApiKeyAuthenticationHandler>
{
    /// <summary>Gets each message's number, in the order they were logged.</summary>
    public List<int> Numbers { get; } = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Numbers.Add(eventId.Id);
}
