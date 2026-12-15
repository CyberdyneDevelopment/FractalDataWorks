using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint minting an API key for an account.
/// </summary>
/// <remarks>
/// One route for both kinds of key. A console shows a person one list of "API keys", and the kind
/// decides which store holds the key and which principal it authenticates as — that is a property
/// of the key, not a reason for a second resource.
/// </remarks>
public abstract class CreateApiKeyEndpointBase : Endpoint<CreateApiKeyRequest, ApiKeyIssued>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CreateApiKeyEndpointBase"/> class.</summary>
    protected CreateApiKeyEndpointBase(
        ILogger logger,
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
        Post("/users/{IdOrName}/keys");
        Summary(s =>
        {
            s.Summary = "Mint an API key";
            s.Description = "Mints a user or agent key. The raw key is in this response and nowhere else.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(CreateApiKeyRequest req, CancellationToken ct)
    {
        var userResult = await UserRouteTarget
            .Resolve(_userProvider, User, req.IdOrName, _logger, ct).ConfigureAwait(false);

        if (userResult.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userResult.Value is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(UserEndpointLog.CreateApiKeyUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResult.Value;

        if (!AccountAuthority.ManagesKeys(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog.ApiKeyOperationNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(UserEndpointLog.CreateApiKeyForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var kind = ApiKeyKinds.ByNameInAnyCase(req.Kind);
        if (ReferenceEquals(kind, ApiKeyKinds.NotFound))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(UserEndpointLog.CreateApiKeyApiKeyKindMustBe(_logger, ApiKeyIssuance.KindNames())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var details = ApiKeyIssuance.Admit(User, req.AuthorizationDetails, _logger);
        if (details.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(details, HttpContext)).ConfigureAwait(false);
            return;
        }

        var issued = await ApiKeyIssuance.Mint(
            kind, HttpContext.RequestServices,
            user.Id, user.Name, req.Label, req.ExpiresAt, details.Value!, _logger, ct).ConfigureAwait(false);

        if (!issued.IsSuccess || issued.Value is null)
        {
            // Why two answers: a failed mint is passed on whole with this endpoint's message after it (FDW-4851); a mint that succeeded
            // with no key has no failure to carry, so this endpoint's message is the failure.
            var failed = issued.IsFailure
                ? GenericResult.Caused(issued, UserEndpointLog.CreateApiKeyReturnedNothing(_logger))
                : GenericResult.Failure(UserEndpointLog.CreateApiKeyReturnedNothing(_logger));
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(failed, HttpContext)).ConfigureAwait(false);
            return;
        }

        UserEndpointLog.ApiKeyMinted(_logger, issued.Value.Kind, req.IdOrName);
        await Send.ResponseAsync(issued.Value, 201, ct).ConfigureAwait(false);
    }
}
