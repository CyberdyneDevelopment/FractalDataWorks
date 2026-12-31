using Fdw.Results;
using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.ErrorHandlers;

/// <summary>
/// Interface for SQL error handlers that dispatch by SQL Server error number.
/// </summary>
public interface ISqlErrorHandler : ITypeOption<int, SqlErrorHandlerBase>
{
    /// <summary>
    /// Gets the SQL Server error numbers that this handler handles.
    /// Multiple numbers can map to the same handler (e.g., -1, 2, 53 all mean connection failed).
    /// </summary>
    IReadOnlyList<int> SqlErrorNumbers { get; }

    /// <summary>
    /// Gets the severity classes (<c>SqlException.Class</c>) that this handler claims for an error whose number no handler claims (FDW-4361).
    /// Empty for a handler that claims numbers only.
    /// </summary>
    IReadOnlyList<int> SqlErrorClasses { get; }

    /// <summary>
    /// Gets a value indicating whether the error condition is retryable.
    /// </summary>
    bool IsRetryable { get; }

    /// <summary>
    /// Gets the code the failure carries besides its messages, for a caller that acts on this error, or null when the messages say all there is.
    /// </summary>
    IResultCode? FailureCode { get; }

    /// <summary>
    /// Creates a structured failure message for this SQL error, logging the error in the process.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message describing the failure.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 119999)]
    IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText);

    /// <summary>
    /// Creates every message a failure for this SQL error carries: the structured message, and for an error
    /// no handler maps, the exception chain flattened after it, so a database error nobody wrote handling
    /// for still says what the database said.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>The messages to return in the failure; the structured message is first.</returns>
    IReadOnlyList<IGenericMessage> CreateFailureMessages(ILogger logger, Exception ex, string commandText);
}
