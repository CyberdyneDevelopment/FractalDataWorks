using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint answering every way an account can sign in.
/// </summary>
/// <remarks>
/// The three methods live in three stores — the password and the keys in AuthDb, the bindings in
/// ConfigurationDb — and a screen that manages them needs all three at once. The capability flags
/// are computed here rather than in the client, because they depend on facts a token does not
/// carry: whether a password already exists, and which tenant the account is homed in.
/// </remarks>
public abstract class GetSignInMethodsEndpointBase : Endpoint<UserScopedRequest, SignInMethodsResponse>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly IUserCredentialService _credentialService;
    private readonly IExternalIdentityConfigurationProvider _externalIdentities;
    private readonly ILogger<GetSignInMethodsEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetSignInMethodsEndpointBase"/> class.</summary>
    protected GetSignInMethodsEndpointBase(
        ILogger<GetSignInMethodsEndpointBase> logger,
        IUserConfigurationProvider userProvider,
        IUserCredentialService credentialService,
        IExternalIdentityConfigurationProvider externalIdentities)
    {
        _logger = logger;
        _userProvider = userProvider;
        _credentialService = credentialService;
        _externalIdentities = externalIdentities;
    }

    /// <summary>Gets the RBAC policy required by this endpoint. Defaults to "users:read".</summary>
    protected virtual string ReadPolicy => "users:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/users/{IdOrName}/sign-in-methods");
        Policies(ReadPolicy);
        Summary(s =>
        {
            s.Summary = "List an account's sign-in methods";
            s.Description = "Password state, external-identity bindings and API keys, with what the calling token may do about each.";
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
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<GetSignInMethodsEndpointBase>.GetSignInMethodsUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResultValue;
        var userId = user.Id;

        var roles = Resolve<ISystemRoleConfiguration>();
        var isPlatformAdmin = roles.IsPlatformAdmin(User);
        // The flags a console disables buttons by are the SAME rule the routes enforce, asked once
        // here. Computing them a second way is how a panel comes to promise what a route refuses.
        var administers = AccountAuthority.Administers(User, user, roles);

        var hasPassword = await _credentialService.HasCredential(userId, "Password", ct).ConfigureAwait(false);
        if (!hasPassword.HasSucceeded(out var hasPasswordValue))
        {
            UserEndpointLog<GetSignInMethodsEndpointBase>.SignInMethodsReadFailed(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(hasPassword, HttpContext)).ConfigureAwait(false);
            return;
        }

        var response = new SignInMethodsResponse
        {
            Password = BuildPasswordState(user, hasPasswordValue, isPlatformAdmin, administers, await PasswordUsable(req.IdOrName, userId, ct).ConfigureAwait(false)),
            CanMintKeys = AccountAuthority.ManagesKeys(User, user, roles),
            CanBind = administers,
        };

        if (response.CanBind)
            await AddBindableIssuers(response, ct).ConfigureAwait(false);

        var added = await AddExternalIdentities(response, userId, ct).ConfigureAwait(false);
        if (added.IsSuccess)
            added = await AddKeys(response, userId, ct).ConfigureAwait(false);

        if (!added.IsSuccess)
        {
            UserEndpointLog<GetSignInMethodsEndpointBase>.SignInMethodsReadFailed(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(added, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(response, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// States the password method, and who may set one.
    /// </summary>
    /// <remarks>
    /// A platform admin may always set a password. Whoever administers the account — the Admin role
    /// in the tenant it is homed in — may set the FIRST one, so a tenant can finish setting up its
    /// own service accounts, and never replaces an existing one: that is a reset, and it belongs to
    /// the platform admin alone.
    /// <para>
    /// Neither may set one the account could not use: when no enabled password flow admits it, setting
    /// is refused with the reason, the way the route refuses it (FDW-910/912).
    /// </para>
    /// </remarks>
    private static PasswordMethodState BuildPasswordState(
        IUserImplementationConfiguration user, bool hasPassword, bool isPlatformAdmin, bool administers, bool? isUsable)
    {
        var state = new PasswordMethodState
        {
            IsSet = hasPassword,
            MustChange = user.MustChangePasswordOnLogin,
            ChangedAt = user.LastPasswordChangedAt,
            IsUsable = isUsable,
            CanSet = (isPlatformAdmin || (administers && !hasPassword)) && isUsable == true,
            CanRemove = hasPassword && administers,
        };

        if (!state.CanSet)
            state.CanSetReason = CannotSetReason(hasPassword, isPlatformAdmin, administers, isUsable);

        return state;
    }

    // Authority first: a caller who may not set a password at all is told that, not something about flows.
    private static string CannotSetReason(bool hasPassword, bool isPlatformAdmin, bool administers, bool? isUsable)
    {
        if (!isPlatformAdmin && !(administers && !hasPassword))
        {
            return hasPassword
                ? "A password is already set; only a platform administrator may reset it."
                : "Only this account's home-tenant administrator or a platform administrator may set its first password.";
        }

        return isUsable == false
            ? "No enabled password sign-in flow admits this account. Give it a role that carries the permission the flow requires first."
            : "Whether this account may sign in with a password could not be decided.";
    }

    // The same question the password routes ask before issuing one (FDW-910), asked here so the
    // panel neither promises a password the route refuses nor hides why a set one does not work. Null when it could not be decided.
    private async Task<bool?> PasswordUsable(string idOrName, Guid userId, CancellationToken ct)
    {
        var usable = await PasswordAdmission.Check(Resolve<ISignInMethodAdmission>(), userId, ct).ConfigureAwait(false);
        if (usable.HasSucceeded(out var usableValue))
            return usableValue;

        // The caller is told in the response: the reason beside CanSet says that it could not be decided.
        usable.LogAndEnd(reason => UserEndpointLog<GetSignInMethodsEndpointBase>.PasswordAdmissionNotShown(_logger, idOrName, reason.Message));
        return null;
    }

    private async Task AddBindableIssuers(SignInMethodsResponse response, CancellationToken ct)
    {
        // The values a binding may name come from the same read that decides whether the caller
        // may bind at all, so a console cannot be told "yes, you may" and left to guess with what.
        var issuers = await Resolve<IExternalIssuerCatalog>().Read(ct).ConfigureAwait(false);
        if (issuers.HasSucceeded(out var issuersValue) && issuersValue is not null)
        {
            response.BindableIssuers = [.. issuersValue.Issuers];
            response.BindableIssuersComplete = issuersValue.IsComplete;
        }
        else
        {
            // The read itself failed rather than one authority within it: nothing is known, and
            // saying so is different from saying this deployment federates with nobody. The caller is told in the response.
            issuers.LogAndEnd(reason => UserEndpointLog<GetSignInMethodsEndpointBase>.BindableIssuersNotRead(_logger, reason.Message));
            response.BindableIssuersComplete = false;
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AddExternalIdentities(SignInMethodsResponse response, Guid userId, CancellationToken ct)
    {
        var bindings = await _externalIdentities
            .Find<ExternalIdentityConfiguration>(b => b.UserId == userId, ct).ConfigureAwait(false);
        if (!bindings.HasSucceeded(out var bindingsValue))
            return bindings.PassUp();

        foreach (var binding in bindingsValue ?? [])
        {
            response.External.Add(new ExternalIdentityState
            {
                BindingId = binding.Id,
                Issuer = binding.Issuer,
                Subject = binding.ExternalSubject,
                InvitedEmail = binding.InvitedEmail,
                IsActive = binding.IsActive,
                // A binding written before the first sign-in carries the subject an administrator
                // supplied; the issuer confirms it the first time it is used. An invitation carries
                // no subject at all until the sign-in that redeems it (FDW-910).
                Status = binding.ExternalSubject is null ? "Invited" : binding.BoundAt is null ? "Pending" : "Bound",
                BoundAt = binding.BoundAt,
            });
        }

        return Result.Succeeded();
    }

    // Every kind's keys, or the failure of the kind that could not list its own: an answer without them would say the account holds none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AddKeys(SignInMethodsResponse response, Guid userId, CancellationToken ct)
    {
        var keys = await ApiKeyIssuance.List(HttpContext.RequestServices, userId, _logger, ct).ConfigureAwait(false);
        if (!keys.HasSucceeded(out var keysValue) || keysValue is null)
            return keys.PassUp();

        foreach (var key in keysValue)
            response.Keys.Add(key);

        return Result.Succeeded();
    }
}
