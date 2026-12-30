using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint for getting a user by ID or username: <c>POST /users/get</c>.
/// </summary>
/// <remarks>
/// A read of one record is a POST, not a GET: a GET is a plain paged list and nothing else. The user is
/// read from the users domain table with one query for one row. The tenant the user serves is on the account,
/// not on that row, so the account is then read from the store and never a cache, which could still hold an
/// audience since changed (FDW-8531). A user that is not there answers 404; a store that could not be read
/// answers with its own status, because "not found" and "could not look" are different facts.
/// </remarks>
public abstract class GetUserEndpointBase : Endpoint<UserScopedRequest, UserResponse>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ISignInLog _signIns;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<GetUserEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="GetUserEndpointBase"/> class.</summary>
    protected GetUserEndpointBase(ILogger<GetUserEndpointBase> logger, IUserConfigurationProvider userProvider, ISignInLog signIns)
    {
        EndpointLogger = logger;
        _userProvider = userProvider;
        _signIns = signIns;
    }

    /// <summary>
    /// Gets the user provider.
    /// </summary>
    protected IUserConfigurationProvider UserProvider => _userProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:read".
    /// </summary>
    protected virtual string ReadPolicy => "users:read";

    /// <inheritdoc />
    public override void Configure()
    {
        // API-66: the body accepts a Guid id OR a username via IdOrName.
        Post("/users/get");
        Policies(ReadPolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(UserScopedRequest req, CancellationToken ct)
    {
        // By id when it parses as one, by name otherwise: the two are the domain record's own properties.
        var byId = Guid.TryParse(req.IdOrName, out var userId);
        var page = await _userProvider.Get(
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterCondition
                    {
                        PropertyName = byId ? nameof(DomainConfiguration.Id) : nameof(DomainConfiguration.Name),
                        Operator = FilterOperators.ByName("Equal"),
                        Value = byId ? (object)userId : req.IdOrName,
                    },
                },
                null, 0, 1, false, null),
            ct).ConfigureAwait(false);

        if (!page.HasSucceeded(out var pageValue))
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(page, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await foreach (var user in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
        {
            var signedIn = await _signIns.LastSignIns([user.Id], ct).ConfigureAwait(false);
            if (!signedIn.HasSucceeded(out var signedInValue))
            {
                var (signInStatus, signInProblem) = ResultHttpStatusMapper.Map(signedIn, HttpContext);
                await Send.ResultAsync(TypedResults.Json(signInProblem, statusCode: signInStatus)).ConfigureAwait(false);
                return;
            }

            UserEndpointLog<GetUserEndpointBase>.ReadingUserAudience(EndpointLogger, req.IdOrName);
            var account = await _userProvider.GetUncached(user.Id, ct).ConfigureAwait(false);
            if (!account.HasSucceeded(out var accountValue))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(account, HttpContext)).ConfigureAwait(false);
                return;
            }

            // Gone between the two reads: it is not there, which is the answer a missing user gets.
            if (accountValue is not { } stored)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<GetUserEndpointBase>.GetUserUserNotFound(EndpointLogger, req.IdOrName)), HttpContext)).ConfigureAwait(false);
                return;
            }

            var response = MapToResponse(user);

            // Absent from the log is "never signed in": the response carries no time, which a screen reads as never.
            response.LastLoginAt = signedInValue!.TryGetValue(user.Id, out var at) ? at : null;
            response.Audience = new UserAudienceAnswer { TenantId = stored.AudienceTenantId };
            await Send.OkAsync(response, ct).ConfigureAwait(false);
            return;
        }

        if (pageValue.Outcome.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(pageValue.Outcome, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (pageValue.Outcome.IsFailure)
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(pageValue.Outcome, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        // API-62: structured 404 envelope.
        await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<GetUserEndpointBase>.GetUserUserNotFound(EndpointLogger, req.IdOrName)), HttpContext)).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps a user, as the users domain table holds it, to a response DTO. Override for custom mapping.
    /// </summary>
    protected abstract UserResponse MapToResponse(UserDomainConfiguration user);
}
