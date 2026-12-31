using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Fdw.Services.Authentication.Abstractions.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authentication.Endpoints;

/// <summary>
/// Abstract base class for retrieving the current authenticated user's information (GET /users/me).
/// Extracts user identity from the authentication context.
/// This is an authenticated endpoint (requires valid credentials).
/// </summary>
/// <typeparam name="TResponse">The response type. Must inherit from <see cref="GetMePayload"/>.</typeparam>
public abstract class GetMeEndpointBase<TResponse> : EndpointWithoutRequest<TResponse>
    where TResponse : GetMePayload, new()
{
    private readonly ILogger<GetMeEndpointBase<TResponse>> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetMeEndpointBase{TResponse}"/> class.
    /// </summary>
    protected GetMeEndpointBase(ILogger<GetMeEndpointBase<TResponse>> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <summary>
    /// Gets the route for this endpoint. Defaults to "/users/me".
    /// </summary>
    protected virtual string Route => "/users/me";

    /// <summary>
    /// Gets the rate limit policy name. Defaults to <see cref="RateLimitPolicyNames.Authenticated"/>.
    /// </summary>
    protected virtual string? RateLimitPolicy => RateLimitPolicyNames.Authenticated;

    /// <summary>
    /// Gets the endpoint summary for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointSummary => "Get current user";

    /// <summary>
    /// Gets the endpoint description for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointDescription =>
        "Returns information about the currently authenticated user including their roles and permissions.";

    /// <summary>
    /// Gets the endpoint tag for OpenAPI grouping.
    /// </summary>
    protected virtual string? EndpointTag => "Authentication";

    /// <inheritdoc/>
    public override void Configure()
    {
        Get(Route);
#if DEVELOP
        AllowAnonymous();
#endif

        if (!string.IsNullOrEmpty(RateLimitPolicy))
        {
            Options(x => x.RequireRateLimiting(RateLimitPolicy));
        }

        if (!string.IsNullOrEmpty(EndpointSummary) || !string.IsNullOrEmpty(EndpointDescription))
        {
            Summary(s =>
            {
                s.Summary = EndpointSummary;
                s.Description = EndpointDescription;
            });
        }

        if (!string.IsNullOrEmpty(EndpointTag))
        {
            Description(x => x.WithTags(EndpointTag));
        }

        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
        var username = User.Identity?.Name;
        if (string.IsNullOrEmpty(username))
        {
            AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.UserIdentityNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.GetMeNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.GettingUserInfo(_logger);

        try
        {
            var result = await GetUserInfo(username, ct).ConfigureAwait(false);
            // The lookup's own failure is the answer (FDW-6466): a user it did not find is a not found by its own code, and any other
            // failure (a refused read, an unreachable store) says what it was.
            if (!result.HasSucceeded(out var resultValue))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.UserInfoRetrieved(_logger, username);
            await Send.OkAsync(resultValue!, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.AuthenticationException(_logger, ex, "get-user-info");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthenticationEndpointLog<GetMeEndpointBase<TResponse>>.GetMeFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Retrieves the user information for the authenticated user.
    /// Implementers must override this to look up user details from the appropriate store.
    /// </summary>
    /// <param name="username">The authenticated username from the claims principal.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the user information response.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TResponse>> GetUserInfo(string username, CancellationToken ct);
}
