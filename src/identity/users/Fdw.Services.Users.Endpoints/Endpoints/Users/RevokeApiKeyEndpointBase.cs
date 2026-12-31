using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint revoking one of an account's API keys.
/// </summary>
/// <remarks>
/// The kind is part of the request because the two kinds live in different stores; revoking asks
/// the store that holds the key rather than guessing and reporting a miss as a success.
/// </remarks>
public abstract class RevokeApiKeyEndpointBase : Endpoint<RevokeApiKeyRequest>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ILogger<RevokeApiKeyEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="RevokeApiKeyEndpointBase"/> class.</summary>
    protected RevokeApiKeyEndpointBase(
        ILogger<RevokeApiKeyEndpointBase> logger,
        IUserConfigurationProvider userProvider)
    {
        _logger = logger;
        _userProvider = userProvider;
    }


    /// <remarks>
    /// No permission policy: an account manages its OWN keys, and a member holds no users:write.
    /// Requiring it would refuse self-service to exactly the people the route exists for. Who may
    /// act on whose keys is <see cref="AccountAuthority.ManagesKeys"/>, which the handler asks — self, the
    /// account's home-tenant administrator, or a platform administrator.
    /// </remarks>
    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/users/{IdOrName}/keys/{KeyId}");
        Summary(s =>
        {
            s.Summary = "Revoke an API key";
            s.Description = "Revokes a user or agent key. The kind says which store holds it.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(RevokeApiKeyRequest req, CancellationToken ct)
    {
        var userResult = await UserRouteTarget
            .Resolve(_userProvider, User, req.IdOrName, _logger, ct).ConfigureAwait(false);

        if (!userResult.HasSucceeded(out var userResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RevokeApiKeyEndpointBase>.RevokeApiKeyUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResultValue;

        if (!AccountAuthority.ManagesKeys(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog<RevokeApiKeyEndpointBase>.ApiKeyOperationNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RevokeApiKeyEndpointBase>.RevokeApiKeyForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var kind = ApiKeyKinds.ByNameInAnyCase(req.Kind);
        if (ReferenceEquals(kind, ApiKeyKinds.NotFound))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RevokeApiKeyEndpointBase>.RevokeApiKeyApiKeyKindMustBe(_logger, ApiKeyIssuance.KindNames())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var result = await kind.Revoke(HttpContext.RequestServices, user.Id, req.KeyId, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result.Caused(UserEndpointLog<RevokeApiKeyEndpointBase>.RevokeApiKeyTheKeyCouldNotBe(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        UserEndpointLog<RevokeApiKeyEndpointBase>.ApiKeyRevoked(_logger, kind.Name, req.IdOrName);
        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
