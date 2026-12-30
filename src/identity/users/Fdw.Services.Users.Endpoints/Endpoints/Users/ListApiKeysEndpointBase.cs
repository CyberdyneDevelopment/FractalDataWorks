using System;
using System.Collections.Generic;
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
/// Generic base endpoint listing an account's API keys, both kinds in one list.
/// </summary>
public abstract class ListApiKeysEndpointBase : Endpoint<UserScopedRequest, List<ApiKeyState>>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ILogger<ListApiKeysEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="ListApiKeysEndpointBase"/> class.</summary>
    protected ListApiKeysEndpointBase(
        ILogger<ListApiKeysEndpointBase> logger,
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
        Get("/users/{IdOrName}/keys");
        Summary(s =>
        {
            s.Summary = "List an account's API keys";
            s.Description = "User keys and agent keys in one list. Raw keys are never listed — only their prefix.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(UserScopedRequest req, CancellationToken ct)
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
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ListApiKeysEndpointBase>.ListApiKeysUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResultValue;

        if (!AccountAuthority.ManagesKeys(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog<ListApiKeysEndpointBase>.ApiKeyOperationNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ListApiKeysEndpointBase>.ListApiKeysForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var keys = await ApiKeyIssuance.List(HttpContext.RequestServices, user.Id, _logger, ct).ConfigureAwait(false);
        if (!keys.HasSucceeded(out var keysValue) || keysValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(keys, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(keysValue, ct).ConfigureAwait(false);
    }
}
