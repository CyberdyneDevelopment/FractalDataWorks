using System;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Tells the query time limit a gateway set apart from the caller's cancel, for a connection that returns the cancel instead of throwing it (FDW-10081).
/// </summary>
/// <remarks>
/// A gateway hands a connection one token, which ends when the caller cancels or when the connection's time limit passes. A connection sees only that its
/// token ended, so it answers a cancel for both. Only the gateway holds the caller's token and the limit apart, so it judges what came back here.
/// </remarks>
public static class QueryTimeLimit
{
    /// <summary>Answers a cancel that the time limit caused as the timeout it is.</summary>
    /// <typeparam name="T">The value type of the result.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="result">What the connection answered.</param>
    /// <param name="limit">The source that ends when the time limit passes, or <see langword="null"/> when the connection has none.</param>
    /// <param name="limitSeconds">The time limit in seconds, for the message.</param>
    /// <param name="logger">The logger the timeout is written to.</param>
    /// <param name="cancellationToken">The caller's own token, not the one the connection was handed.</param>
    /// <returns>
    /// The timeout failure when <paramref name="result"/> is a cancel, the limit passed and the caller did not cancel; otherwise <paramref name="result"/> as
    /// it is. The caller's cancel wins when both happened: the caller no longer wants the answer either way.
    /// </returns>
    [ReturnsResultCodes(111000)]
    [ReturnsCodesOfArgument(nameof(result))]
    public static Result<T> Judge<T, TOwner>(
        Result<T> result, CancellationTokenSource? limit, int limitSeconds, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        if (!result.IsCancelled || limit is null)
            return result;

        return limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested
            ? Failure.From(ConnectionLimitLog<TOwner>.QueryTimeoutExceeded(logger, Guid.Empty, limitSeconds))
            : result;
    }
}
