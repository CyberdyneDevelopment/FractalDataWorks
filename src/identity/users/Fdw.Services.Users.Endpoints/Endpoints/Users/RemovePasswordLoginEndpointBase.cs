using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint removing an account's password login.
/// </summary>
/// <remarks>
/// <para>
/// The counterpart of <see cref="SetPasswordLoginEndpointBase"/>: an operator who onboarded somebody
/// with a password and then moved them to single sign-on or an API key takes the password away here.
/// Before FDW-910 only the agent-key bootstrap could deactivate a password.
/// </para>
/// <para>
/// Whoever administers the account may do it — the platform administrator or the account's home-tenant
/// administrator. Removing a way in cannot take over an account, so it does not need the platform-only
/// authority a reset does. The account keeps every other way in; removing its last one leaves an
/// account nobody can sign in to, which is a legitimate thing for an operator to want.
/// </para>
/// </remarks>
public abstract class RemovePasswordLoginEndpointBase : Endpoint<UserScopedRequest>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly IUserCredentialService _credentialService;
    private readonly ILogger<RemovePasswordLoginEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="RemovePasswordLoginEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userProvider">Resolves the account.</param>
    /// <param name="credentialService">Removes the password.</param>
    protected RemovePasswordLoginEndpointBase(
        ILogger<RemovePasswordLoginEndpointBase> logger,
        IUserConfigurationProvider userProvider,
        IUserCredentialService credentialService)
    {
        _logger = logger;
        _userProvider = userProvider;
        _credentialService = credentialService;
    }

    /// <summary>Gets the RBAC policy required by this endpoint. Defaults to "users:write".</summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/users/{IdOrName}/password-login");
        Policies(WritePolicy);
        Summary(s =>
        {
            s.Summary = "Remove an account's password login";
            s.Description = "Disables the account's password so it can no longer sign in with one. Other sign-in methods are untouched. Allowed for a platform administrator and for the account's home-tenant administrator.";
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

        // Row-level security hides accounts outside the caller's tenant, so "not found" also covers
        // "not yours to see".
        if (!userResult.HasSucceeded(out var userResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RemovePasswordLoginEndpointBase>.RemovePasswordLoginUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResultValue;

        if (!AccountAuthority.Administers(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog<RemovePasswordLoginEndpointBase>.PasswordRemovalNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RemovePasswordLoginEndpointBase>.RemovePasswordLoginForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<RemovePasswordLoginEndpointBase>.UserSignInServicesMissing(_logger, req.IdOrName)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var hasPassword = await _credentialService.HasCredential(user.Id, "Password", ct).ConfigureAwait(false);
        if (!hasPassword.HasSucceeded(out var hasPasswordValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(hasPassword, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!hasPasswordValue)
        {
            // Sent again after the password was removed and the sign-ins were not ended: they are ended now (FDW-8406).
            var again = await UserSignIns.End(revocations, user.Id, req.IdOrName, _logger, ct).ConfigureAwait(false);
            Result answer = again.IsSuccess
                ? Failure.From(UserEndpointLog<RemovePasswordLoginEndpointBase>.PasswordLoginAbsent(_logger, req.IdOrName))
                : again;
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        var removed = await _credentialService.Remove(user.Id, "Password", ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        UserEndpointLog<RemovePasswordLoginEndpointBase>.PasswordLoginRemoved(_logger, req.IdOrName);
        var ended = await UserSignIns.End(revocations, user.Id, req.IdOrName, _logger, ct).ConfigureAwait(false);
        var followed = await UserSignIns.Record(
            TryResolve<IAdministrativeAudit>(), ended, "UserPasswordLoginRemoved", user.Id, req.IdOrName, null, null, _logger).ConfigureAwait(false);
        if (!followed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(followed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
