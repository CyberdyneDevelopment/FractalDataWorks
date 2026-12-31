using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint removing an external-identity binding from an account.
/// </summary>
/// <remarks>
/// Removing the binding does not disable the account: the next sign-in through that provider is
/// simply unbound again, and whether it provisions a new account is the provisioner's decision.
/// </remarks>
public abstract class UnbindExternalIdentityEndpointBase : Endpoint<UnbindExternalIdentityRequest>
{
    private const string ExternalIdentityDomain = "ExternalIdentity";

    private readonly IUserConfigurationProvider _userProvider;
    private readonly IExternalIdentityConfigurationProvider _externalIdentities;
    private readonly ILogger<UnbindExternalIdentityEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnbindExternalIdentityEndpointBase"/> class.</summary>
    protected UnbindExternalIdentityEndpointBase(
        ILogger<UnbindExternalIdentityEndpointBase> logger,
        IUserConfigurationProvider userProvider,
        IExternalIdentityConfigurationProvider externalIdentities)
    {
        _logger = logger;
        _userProvider = userProvider;
        _externalIdentities = externalIdentities;
    }

    /// <summary>Gets the RBAC policy required by this endpoint. Defaults to "users:write".</summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/users/{IdOrName}/external-identities/{BindingId}");
        Policies(WritePolicy);
        Summary(s =>
        {
            s.Summary = "Remove an external-identity binding";
            s.Description = "Unbinds a provider's subject from this account.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(UnbindExternalIdentityRequest req, CancellationToken ct)
    {
        var userResult = (await UserRouteTarget
            .Resolve(_userProvider, User, req.IdOrName, _logger, ct).ConfigureAwait(false)).WhenAbsent(
                () => Failure.From(UserEndpointLog<UnbindExternalIdentityEndpointBase>.UnbindExternalIdentityUserNotFound(_logger)));

        if (!userResult.HasSucceeded(out var userValue) || userValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userValue;

        if (!AccountAuthority.Administers(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog<UnbindExternalIdentityEndpointBase>.ApiKeyOperationNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<UnbindExternalIdentityEndpointBase>.UnbindExternalIdentityForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<UnbindExternalIdentityEndpointBase>.UserSignInServicesMissing(_logger, req.IdOrName)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // The binding is read back before it is removed: a binding id that belongs to another
        // account is a not-found here, never a delete of someone else's row.
        var bindings = await _externalIdentities
            .Find<ExternalIdentityConfiguration>(b => b.UserId == user.Id && b.Id == req.BindingId, ct)
            .ConfigureAwait(false);
        // A failed read is answered with its own code; only no binding of this account answers not found (FDW-8952).
        if (!bindings.HasSucceeded(out var bindingsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(bindings, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (bindingsValue is not { Count: > 0 })
        {
            // Sent again after the binding was removed and the sign-ins were not ended: they are ended now (FDW-8406).
            var again = await UserSignIns.End(revocations, user.Id, req.IdOrName, _logger, ct).ConfigureAwait(false);
            Result answer = again.IsSuccess
                ? Failure.From(UserEndpointLog<UnbindExternalIdentityEndpointBase>.UnbindExternalIdentityNotFound(_logger))
                : again;
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        var deleteResult = await _externalIdentities
            .Delete(bindingsValue[0].Id, ct).ConfigureAwait(false);
        if (!deleteResult.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(deleteResult.Caused(UserEndpointLog<UnbindExternalIdentityEndpointBase>.UnbindExternalIdentityTheBindingCouldNotBe(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        UserEndpointLog<UnbindExternalIdentityEndpointBase>.ExternalIdentityUnbound(_logger, req.IdOrName);
        var ended = await UserSignIns.End(revocations, user.Id, req.IdOrName, _logger, ct).ConfigureAwait(false);
        var followed = await UserSignIns.Record(
            TryResolve<IAdministrativeAudit>(), ended, "UserExternalIdentityUnbound", user.Id, req.IdOrName, bindingsValue[0].Id.ToString(), null, _logger).ConfigureAwait(false);
        if (!followed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(followed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
