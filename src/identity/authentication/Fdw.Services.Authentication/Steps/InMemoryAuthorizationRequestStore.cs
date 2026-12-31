using System;
using System.Collections.Concurrent;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Steps;

/// <summary>
/// Holds authorization requests in process memory between the redirect and the return.
/// </summary>
/// <remarks>
/// Correct only on one instance, for the same reason the in-memory execution store is: a caller can
/// return to a different node than the one that sent them, and the verifier that node stored is not
/// there. Behind a load balancer this presents as intermittent login failure that looks like the
/// provider's fault.
/// </remarks>
public sealed class InMemoryAuthorizationRequestStore : IAuthorizationRequestStore
{
    private readonly ConcurrentDictionary<string, AuthorizationRequest> _requests = new(StringComparer.Ordinal);
    private readonly ILogger<InMemoryAuthorizationRequestStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="InMemoryAuthorizationRequestStore"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public InMemoryAuthorizationRequestStore(ILogger<InMemoryAuthorizationRequestStore>? logger = null)
        => _logger = logger ?? NullLogger<InMemoryAuthorizationRequestStore>.Instance;

    /// <inheritdoc />
    [ReturnsResultCodes(21220, 41222, 91221)]
    public Result Store(string state, AuthorizationRequest request)
    {
        if (string.IsNullOrWhiteSpace(state))
            return Failure.From(RequestStoreLog<InMemoryAuthorizationRequestStore>.StateMissing(_logger));

        if (request is null)
            return Failure.From(RequestStoreLog<InMemoryAuthorizationRequestStore>.RequestMissing(_logger));

        if (!_requests.TryAdd(state, request))
            return Failure.From(RequestStoreLog<InMemoryAuthorizationRequestStore>.StateReused(_logger));

        RequestStoreLog<InMemoryAuthorizationRequestStore>.Stored(_logger, request.Issuer);
        return Result.Succeeded();
    }

    [ReturnsResultCodes(21223)]
    private Result<AuthorizationRequest> Consume(string state)
    {
        if (!_requests.TryRemove(state, out var request))
            return Failure.From(RequestStoreLog<InMemoryAuthorizationRequestStore>.NoSuchRequest(_logger));

        RequestStoreLog<InMemoryAuthorizationRequestStore>.Consumed(_logger, request.Issuer);
        return Result<AuthorizationRequest>.Succeeded(request);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21220, 21223)]
    public Result<AuthorizationRequest> TryConsume(string state)
        => string.IsNullOrWhiteSpace(state)
            ? Failure.From(RequestStoreLog<InMemoryAuthorizationRequestStore>.StateMissing(_logger))
            // TryRemove, so consuming is one operation. A check-then-act pair is a window two
            // concurrent callbacks both pass through, which is the replay this prevents.
            : Consume(state);
}
