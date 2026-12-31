using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Abstract base class for creating a one-time set-password link for a user
/// (POST /users/{IdOrName}/password-link, FDW-941).
/// </summary>
/// <remarks>
/// <para>
/// The link is returned so an administrator can share it however suits them, and when the request asks
/// it is also emailed to the user. Whoever opens it can set the user's password once, until it expires;
/// a newer link for the same user replaces it.
/// </para>
/// <para>
/// Only the platform administrator may do this, exactly as for <see cref="ResetPasswordEndpointBase"/>:
/// holding the link is holding the right to set the password. The same sign-in admission check applies,
/// because a password no sign-in flow accepts is a credential that should not exist (FDW-910).
/// </para>
/// </remarks>
public abstract class CreatePasswordLinkEndpointBase : Endpoint<CreatePasswordLinkRequest, PasswordLinkResponse>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly IPasswordLinkService _linkService;
    private readonly ILogger<CreatePasswordLinkEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreatePasswordLinkEndpointBase"/> class.
    /// </summary>
    /// <param name="userProvider">The user configuration provider.</param>
    /// <param name="linkService">Creates and stores the link.</param>
    /// <param name="logger">The logger.</param>
    protected CreatePasswordLinkEndpointBase(
        IUserConfigurationProvider userProvider,
        IPasswordLinkService linkService,
        ILogger<CreatePasswordLinkEndpointBase> logger)
    {
        _userProvider = userProvider;
        _linkService = linkService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:write".
    /// </summary>
    protected virtual string WritePolicy => "users:write";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/users/{IdOrName}/password-link");
        Policies(WritePolicy);
        Summary(s =>
        {
            s.Summary = "Create a set-password link for a user";
            s.Description = "Creates a one-time link that lets whoever opens it set the user's password, returns it to share, and emails it to the user when asked. Platform administrator only.";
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
    public override async Task HandleAsync(CreatePasswordLinkRequest req, CancellationToken ct)
    {
        if (!Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User))
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkRequiresPlatformAdmin(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        try
        {
            await CreateLink(req, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.OperationFailed(_logger, ex, "password-link", req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    private async Task CreateLink(CreatePasswordLinkRequest req, CancellationToken ct)
    {
        var userResult = Guid.TryParse(req.IdOrName, out var requestedId)
            ? await _userProvider.Get(requestedId, ct).ConfigureAwait(false)
            : await _userProvider.Get(req.IdOrName, ct).ConfigureAwait(false);
        if (!userResult.HasSucceeded(out var userResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Credentials key on the user's durable id -- the Users domain row's.
        var user = userResultValue;
        if (!await PasswordUsable(user.Id, req.IdOrName, ct).ConfigureAwait(false))
            return;

        var read = await ReadSettings(ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        var settings = readValue;

        if (CallerId() is not { } createdBy)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkTheAdministratorCreatingTheLink(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var created = await _linkService
            .CreateLink(user.Id, createdBy, DateTimeOffset.UtcNow.AddMinutes(settings.LifetimeMinutes), ct)
            .ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(created, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (createdValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkReturnedNothing(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkCreated(_logger, user.Name, createdValue.ExpiresAt);

        // The token goes in the fragment: a browser never sends it to a server, so it stays out of
        // access logs and Referer headers.
        var response = new PasswordLinkResponse
        {
            Link = $"{settings.Url}#token={Uri.EscapeDataString(createdValue.RawToken)}",
            ExpiresAt = createdValue.ExpiresAt,
        };

        if (req.Send)
            await EmailLink(user, response, ct).ConfigureAwait(false);

        await Send.OkAsync(response, ct).ConfigureAwait(false);
    }

    // The same two refusals as a password reset: a password no sign-in flow accepts should not be
    // created, and an admission that cannot be decided is refused rather than assumed.
    private async Task<bool> PasswordUsable(Guid userId, string idOrName, CancellationToken ct)
    {
        var usable = await PasswordAdmission.Check(Resolve<ISignInMethodAdmission>(), userId, ct).ConfigureAwait(false);
        if (!usable.HasSucceeded(out var usableValue))
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordAdmissionUndecided(_logger, idOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(usable, HttpContext)).ConfigureAwait(false);
            return false;
        }

        if (!usableValue)
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordNotUsable(_logger, "create a password link", idOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkNoEnabledPasswordSignIn(_logger)), HttpContext)).ConfigureAwait(false);
            return false;
        }

        return true;
    }

    // The two settings a link needs. Neither has a default: a missing one is named in the log and the
    // request is refused, and one that cannot be read is answered with the read's own failure (FDW-8119).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(int LifetimeMinutes, string Url)>> ReadSettings(CancellationToken ct)
    {
        var settings = Resolve<IEffectiveSettingsProvider>();

        var lifetime = await settings.Read<int>(SettingDefinitions.PasswordLinkLifetimeMinutes, null, null, ct).ConfigureAwait(false);
        if (!lifetime.HasSucceeded(out var lifetimeValue) || lifetimeValue is not { } lifetimeStated)
        {
            return lifetime.PassUp<(int LifetimeMinutes, string Url)>();
        }

        if (!lifetimeStated.TryGetValue(out var lifetimeMinutes) || lifetimeMinutes <= 0)
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkSettingMissing(_logger, SettingDefinitions.PasswordLinkLifetimeMinutes);
            return Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkPasswordLinksAreNotConfigured(_logger));
        }

        var address = await settings.Read<string>(SettingDefinitions.PasswordLinkUrl, null, null, ct).ConfigureAwait(false);
        if (!address.HasSucceeded(out var addressValue) || addressValue is not { } addressStated)
        {
            return address.PassUp<(int LifetimeMinutes, string Url)>();
        }

        if (!addressStated.TryGetValue(out var url) || string.IsNullOrWhiteSpace(url))
        {
            UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkSettingMissing(_logger, SettingDefinitions.PasswordLinkUrl);
            return Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.CreatePasswordLinkPasswordLinksAreNotConfigured(_logger));
        }

        return Result<(int LifetimeMinutes, string Url)>.Succeeded((lifetimeMinutes, url));
    }

    // The administrator making the request, recorded on the link as who allowed it.
    private Guid? CallerId() =>
        Resolve<IAuthenticationContextAccessor>().Current is { } caller && Guid.TryParse(caller.UserId, out var callerId)
            ? callerId
            : null;

    // Emails the link to the user. A failure here does not undo the link: the administrator still has it
    // and can share it another way, so the response says why it was not sent.
    private async Task EmailLink(IUserImplementationConfiguration user, PasswordLinkResponse response, CancellationToken ct)
    {
        var sent = await SendEmail(user, response, ct).ConfigureAwait(false);
        response.Sent = sent.IsSuccess;
        if (!sent.IsSuccess)
        {
            // The link is made, and the caller is told in the response why it was not emailed.
            sent.LogAndEnd(reason => UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkAnsweredNotSent(_logger, user.Name, reason.Message));
            response.NotSentReason = sent.CurrentMessage;
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SendEmail(IUserImplementationConfiguration user, PasswordLinkResponse response, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
            return Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkNotSent(_logger, user.Name, "the user has no email address"));

        // Why a setting: the channel is configured data, as a notification rule's is; no name is assumed.
        var read = await Resolve<IEffectiveSettingsProvider>().Read<string>(SettingDefinitions.PasswordLinkNotificationChannel, null, null, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<string>().WithoutValue();

        if (!stated.TryGetValue(out var channel) || string.IsNullOrWhiteSpace(channel))
            return Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkNotSent(_logger, user.Name, $"the setting '{SettingDefinitions.PasswordLinkNotificationChannel}' is not set"));

        if (TryResolve<INotificationDispatcher>() is not { } dispatcher)
            return Failure.From(UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkNotSent(_logger, user.Name, "this host has no notification dispatcher"));

        var sent = await dispatcher
            .Send(
                new NotificationRequest(
                    channel,
                    [user.Email],
                    "Set your password",
                    string.Create(CultureInfo.InvariantCulture, $"An administrator created a link for you to set your password:{Environment.NewLine}{Environment.NewLine}{response.Link}{Environment.NewLine}{Environment.NewLine}It works once, until {response.ExpiresAt:u}. If you did not expect it, ignore this message."),
                    // A password link is ordinary account mail: the endpoint states its priority, nothing defaults it.
                    NotificationPriorities.Normal),
                ct)
            .ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (sent.IsCancelled)
            return sent.WithoutValue();

        if (!sent.HasSucceeded(out _))
            return sent.Caused(UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkNotSent(_logger, user.Name, "the email channel did not send it")).WithoutValue();

        UserEndpointLog<CreatePasswordLinkEndpointBase>.PasswordLinkSent(_logger, user.Name);
        return Result.Succeeded();
    }
}
