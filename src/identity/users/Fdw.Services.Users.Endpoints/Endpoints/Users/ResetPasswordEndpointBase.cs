using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Users;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Abstract base class for resetting a user's password (POST /users/{UserId}/reset-password).
/// </summary>
/// <remarks>
/// <para>
/// Only the PLATFORM administrator may do this — an Admin acting in the global tenant. A tenant's
/// admin never sets anyone's password (FDW-825); they can require the user to change it at next
/// login instead (<see cref="RequirePasswordChangeEndpointBase"/>). Before this, any holder of
/// <c>users:write</c> in any tenant could set any user's password, the global admin's included.
/// </para>
/// <para>
/// The password set here is a temporary one: the account is marked to change it at next login, so
/// the user replaces it with one only they know. This is how a user who has forgotten their
/// password gets back in.
/// </para>
/// </remarks>
public abstract class ResetPasswordEndpointBase : Endpoint<ResetPasswordRequest>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly IUserCredentialService _credentialService;
    private readonly ILogger<ResetPasswordEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResetPasswordEndpointBase"/> class.
    /// </summary>
    /// <param name="userProvider">The user configuration provider.</param>
    /// <param name="credentialService">The user credential service.</param>
    /// <param name="logger">The logger.</param>
    protected ResetPasswordEndpointBase(
        IUserConfigurationProvider userProvider,
        IUserCredentialService credentialService,
        ILogger<ResetPasswordEndpointBase> logger)
    {
        _userProvider = userProvider;
        _credentialService = credentialService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the user provider.
    /// </summary>
    protected IUserConfigurationProvider UserProvider => _userProvider;

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:write".
    /// </summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/users/{IdOrName}/reset-password");
        Policies(WritePolicy);
        Summary(s =>
        {
            s.Summary = "Reset a user's password";
            s.Description = "Resets the specified user's password. Requires admin privileges.";
        });
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        if (!Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User))
        {
            UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordRequiresPlatformAdmin(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        try
        {
            var userResult = Guid.TryParse(req.IdOrName, out var requestedId)
            ? await _userProvider.Get(requestedId, ct).ConfigureAwait(false)
            : await _userProvider.Get(req.IdOrName, ct).ConfigureAwait(false);
            if (!userResult.HasSucceeded(out var user))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (user is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            // Credentials key on the user's durable id -- the Users domain row's -- not on the
            // implementation row's own Id; the change-password path keys on the same one.
            var userId = user.Id;

            // A password nobody can sign in with is a credential that should not exist (FDW-910).
            var usable = await PasswordAdmission.Check(Resolve<ISignInMethodAdmission>(), userId, ct).ConfigureAwait(false);
            if (!usable.HasSucceeded(out var usableValue))
            {
                UserEndpointLog<ResetPasswordEndpointBase>.PasswordAdmissionUndecided(_logger, req.IdOrName);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(usable, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!usableValue)
            {
                UserEndpointLog<ResetPasswordEndpointBase>.PasswordNotUsable(_logger, "reset the password", req.IdOrName);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordNoEnabledPasswordSignIn(_logger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            var storeResult = await _credentialService.Store(userId, "Password", req.NewPassword, ct).ConfigureAwait(false);
            if (!storeResult.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(storeResult.Caused(UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordFailedToResetPassword(_logger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            // Store clears the must-change mark, so it is set again afterwards: the password an
            // administrator chose is temporary, and the user replaces it at their next sign-in.
            var forceResult = await _credentialService.ForcePasswordChange(userId, ct).ConfigureAwait(false);
            if (!forceResult.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(forceResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            UserEndpointLog<ResetPasswordEndpointBase>.OperationFailed(_logger, ex, "reset-password", req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ResetPasswordEndpointBase>.ResetPasswordFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
