using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.Authentication.Abstractions.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authentication.Endpoints;

/// <summary>
/// Abstract base class for changing the current user's password (POST /users/me/password).
/// </summary>
public abstract class ChangePasswordEndpointBase : Endpoint<ChangePasswordRequest>
{
    private readonly ILogger<ChangePasswordEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangePasswordEndpointBase"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    protected ChangePasswordEndpointBase(ILogger<ChangePasswordEndpointBase> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/users/me/password");
        Summary(s =>
        {
            s.Summary = "Change current user's password";
            s.Description = "Changes the authenticated user's password after verifying the current password.";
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
    public override async Task HandleAsync(ChangePasswordRequest req, CancellationToken ct)
    {
        var username = User.Identity?.Name;
        if (string.IsNullOrEmpty(username))
        {
            AuthenticationEndpointLog<ChangePasswordEndpointBase>.UserIdentityNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthenticationEndpointLog<ChangePasswordEndpointBase>.ChangePasswordNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        AuthenticationEndpointLog<ChangePasswordEndpointBase>.PasswordChangeRequested(_logger, username);

        try
        {
            var result = await PerformChangePassword(username, req.CurrentPassword, req.NewPassword, ct).ConfigureAwait(false);

            if (result.IsCancelled)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!result.IsSuccess)
            {
                AuthenticationEndpointLog<ChangePasswordEndpointBase>.PasswordChangeFailed(_logger, username);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Refused(result), HttpContext)).ConfigureAwait(false);
                return;
            }

            AuthenticationEndpointLog<ChangePasswordEndpointBase>.PasswordChanged(_logger, username);
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AuthenticationEndpointLog<ChangePasswordEndpointBase>.AuthenticationException(_logger, ex, "change-password");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthenticationEndpointLog<ChangePasswordEndpointBase>.ChangePasswordFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs the password change operation. Implementers must override this to
    /// verify the current password and set the new password.
    /// </summary>
    /// <param name="username">The authenticated username.</param>
    /// <param name="currentPassword">The user's current password.</param>
    /// <param name="newPassword">The new password to set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating success or failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> PerformChangePassword(
        string username, string currentPassword, string newPassword, CancellationToken ct);

    // A wrong current password answers 400: a 401 would tell the client that the person's own sign-in is no longer valid.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Refused(Result result)
        => ReferenceEquals(FailureCategory.Of(result), ResultCategories.Auth)
            ? Failure.Combine([Failure.From(AuthenticationEndpointLog<ChangePasswordEndpointBase>.ChangePasswordPasswordChangeFailedVerifyYour(_logger)), result])
            : result;
}
