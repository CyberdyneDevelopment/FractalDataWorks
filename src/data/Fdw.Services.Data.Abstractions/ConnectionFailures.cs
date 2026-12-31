using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// The failure of a connection the connection provider would not give (FDW-4211): the provider's own messages first, the data layer's sentence last.
/// </summary>
/// <remarks>
/// A run's failure is classified by its first coded failure message and the HTTP answer reads the same message, so a connection the provider refused (a disabled one answers a
/// Refused code, FDW-3951) must keep that code in front; a failure built from the data layer's wrapper alone was classified by the wrapper (Missing), and the failure rule counted
/// a pipeline for a connection nobody could use. The sentence every reader prints, the last message, stays the data layer's.
/// </remarks>
public static class ConnectionFailures
{
    /// <summary>The key of the failure's details that holds the Id of the connection that raised it (FDW-4279).</summary>
    public const string ConnectionIdKey = "connectionId";

    /// <summary>Builds the failure of a connection lookup from the provider's failure and the data layer's own message.</summary>
    /// <typeparam name="T">The type of value the lookup's caller returns when it succeeds.</typeparam>
    /// <param name="cause">The failed result the connection provider returned.</param>
    /// <param name="context">The data layer's message, which says which data store or connection was being resolved.</param>
    /// <returns>
    /// For a cause that did not succeed, the cause whole, its messages then the context: its status, code, inner result and details carry over, so a
    /// connection that raised it is still named (FDW-4279) and a cancel stays a cancel (FDW-6064). For a cause that succeeded with no value, a failure of
    /// its messages then the context, with its details.
    /// </returns>
    /// <remarks>
    /// Why <see cref="Result.Caused"/> for a cause that did not succeed: a failure built from its messages turned a caller's cancel into a failure
    /// and dropped the cause's code and inner result. A success with no value has nothing to pass up, so the lookup failed here.
    /// </remarks>
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(cause), nameof(context))]
    public static Result<T> Caused<T>(Result cause, IGenericMessage context)
        => cause.IsSuccess ? NoValue<T>(cause, context) : cause.Caused(context).PassUp<T>();

    // The lookup succeeded and gave nothing: the failure is the data layer's, after the provider's own messages, which keep their details (FDW-4279).
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(cause), nameof(context))]
    private static Result<T> NoValue<T>(Result cause, IGenericMessage context)
    {
        var failure = Failure.From(new List<IGenericMessage>(cause.Messages) { context });
        return cause.Details is { } details
            ? failure.WithDetails(details)
            : failure;
    }

    /// <summary>States that a connection raised a failure (FDW-4279).</summary>
    /// <typeparam name="T">The type of value the operation returns when it succeeds.</typeparam>
    /// <param name="failure">The failed result the connection returned.</param>
    /// <param name="connectionId">The Id of the connection that raised it.</param>
    /// <returns>
    /// The failure with its Code, messages and chain unchanged and the connection named in its details; a result whose status is not a failure (a cancel)
    /// unchanged and naming no connection, because a connection is never blamed for a cancel (FDW-6064).
    /// </returns>
    [ReturnsCodesOfArgument(nameof(failure))]
    [ReturnsResultCodes(91010)]
    public static Result<T> RaisedBy<T>(Result failure, Guid connectionId)
        => failure.IsFailure
            ? failure.WithDetails(ResultDetails.Create(ConnectionIdKey, connectionId.ToString("D"))).PassUp<T>()
            : failure.PassUp<T>();

    /// <summary>Reads the connection a failure names as its raiser (FDW-4279).</summary>
    /// <param name="failure">The failed result.</param>
    /// <returns>
    /// The Id of the connection that raised it; null when the failure names none, which means a connection did not raise it, and null for a result whose
    /// status is not a failure (a cancel), which no connection raised (FDW-6064).
    /// </returns>
    public static Guid? ConnectionOf(Result failure)
    {
        if (!failure.IsFailure)
        {
            return null;
        }

        foreach (var details in failure.DetailsChain)
        {
            if (details.Data.TryGetValue(ConnectionIdKey, out var named)
                && named is string text
                && Guid.TryParse(text, out var id))
            {
                return id;
            }
        }

        return null;
    }
}
