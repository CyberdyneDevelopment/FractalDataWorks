using Fdw.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;
using ActingAs = (System.Collections.Generic.IReadOnlyList<System.Security.Claims.Claim> Claims, System.Collections.Generic.IReadOnlyCollection<string> Permissions);

namespace Fdw.Services.Authentication.Validation;

/// <summary>
/// Validates the opaque credentials this host mints itself — agent keys and personal access tokens.
/// </summary>
/// <remarks>
/// <para>
/// The sibling of the JWT options for credentials that carry no claims of their own. A bearer token
/// states who it is and this host checks the signature; an agent key or PAT states nothing —
/// it is a lookup key, and everything the principal knows is read from the row it matches.
/// </para>
/// <para>
/// Which means the identity is BUILT here rather than parsed, and that is why permission claims are
/// resolved in this handler. A JWT arrives with its permissions already baked in at issuance; an
/// opaque credential has no issuance moment to bake them at, so a caller authenticated this way and
/// given no permissions would be authenticated and unable to do anything.
/// </para>
/// </remarks>
internal sealed class ApiKeyAuthenticationHandler : IAuthenticationHandler
{
    private const string BearerPrefix = "Bearer ";
    private const string SignInRecordedKey = "Fdw.SignInRecorded";

    private readonly IUserPermissions _permissions;
    private readonly IAuthenticationServiceConfigurationProvider _configuration;
    private readonly ILogger<ApiKeyAuthenticationHandler> _log;

    private AuthenticationScheme? _scheme;
    private HttpContext? _context;

    /// <summary>Initializes a new instance of the <see cref="ApiKeyAuthenticationHandler"/> class.</summary>
    /// <param name="permissions">Resolves the permissions the credential's owner holds.</param>
    /// <param name="configuration">Reads the declared ApiKey service, for the permission each key kind requires.</param>
    /// <param name="logger">The logger for validation outcomes.</param>
    public ApiKeyAuthenticationHandler(
        IUserPermissions permissions,
        IAuthenticationServiceConfigurationProvider configuration,
        ILogger<ApiKeyAuthenticationHandler>? logger = null)
    {
        _permissions = permissions;
        _configuration = configuration;
        _log = logger ?? NullLogger<ApiKeyAuthenticationHandler>.Instance;
    }

    /// <inheritdoc />
    public Task InitializeAsync(AuthenticationScheme scheme, HttpContext context)
    {
        _scheme = scheme;
        _context = context;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<AuthenticateResult> AuthenticateAsync()
    {
        if (_scheme is null || _context is null)
        {
            return AuthenticateResult.NoResult();
        }

        var header = _context.Request.Headers.Authorization.ToString();
        if (!ApiKeyAuthenticationType.IsOpaqueCredential(header))
        {
            return AuthenticateResult.NoResult();
        }

        var raw = header[BearerPrefix.Length..].Trim();

        // Everything read from here to the ticket is a platform lookup made before the request has a caller: the key's row, the tenant it acts
        // in, the service's own row, the owner's claims. One system context covers all of them (FDW-8858), so a read added to this path later
        // cannot be left to open its connection with no context and write the deny-principal warning for a request that is being let in.
        if (_context.RequestServices.GetService<IAuthenticationContextAccessor>() is not { } accessor)
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.CredentialServiceNotRegistered(_log, nameof(IAuthenticationContextAccessor), "API key");
            return AuthenticateResult.Fail("API key validation failed.");
        }

        using var systemScope = new SystemAuthenticationContextScope(accessor);

        // The key's kind is the one whose own format it is (FDW-8372): each kind owns its format, read from its service's configuration
        // (FDW-939), and is asked in turn. A key no kind recognises, or more than one does, is refused; one kind is never assumed because
        // another said no, so whoever reads the log can tell which credential failed.
        var kind = await KindOf(raw, _context!.RequestAborted).ConfigureAwait(false);
        if (kind.IsCancelled) return AuthenticateResult.NoResult();

        if (!kind.HasSucceeded(out var kindValue))
            return AuthenticateResult.Fail(new UnsuccessfulResultException(kind.WithoutValue()));

        return kindValue is not { } recognised
            ? AuthenticateResult.Fail("API key validation failed.")
            : await Authenticate(recognised, raw, _context!.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// The one kind that recognises the key. A failure refuses it: no kind does, more than one does, or a kind could not read its format.
    /// A cancel passes up whole, so it is never logged or answered as a refused key.
    /// </summary>
    /// <param name="raw">The key as presented.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IApiKeyKind>> KindOf(string raw, CancellationToken cancellationToken)
    {
        var recognising = new List<IApiKeyKind>();
        foreach (var kind in ApiKeyKinds.All())
        {
            var recognises = await kind.Recognises(_context!.RequestServices, raw, cancellationToken).ConfigureAwait(false);
            if (recognises.IsCancelled) return recognises.PassUp<IApiKeyKind>();

            if (!recognises.HasSucceeded(out var recognisesValue))
            {
                return recognises.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.CredentialKindUnresolved(_log, kind.Credential)).PassUp<IApiKeyKind>();
            }

            if (recognisesValue)
            {
                recognising.Add(kind);
            }
        }

        if (recognising is [var only])
        {
            return Result<IApiKeyKind>.Succeeded(only);
        }

        return Failure.From(recognising.Count == 0
            ? AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyKindNotRecognised(_log, string.Join(", ", ApiKeyKinds.All().Select(k => k.Name)))
            : AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyKindAmbiguous(_log, string.Join(", ", recognising.Select(k => k.Name))));
    }

    /// <summary>
    /// Authenticates a key through its kind: the kind validates it, the owner's acting claims are resolved, the kind's configured
    /// permission is checked, and the claims are the owner's <c>sub</c>, the kind's own, the acting ones, then the RFC 9396 details it carries of its owner's grant.
    /// </summary>
    /// <param name="kind">The kind that recognised the key.</param>
    /// <param name="raw">The key as presented.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    private async Task<AuthenticateResult> Authenticate(IApiKeyKind kind, string raw, CancellationToken cancellationToken)
    {
        var result = await kind.Validate(_context!.RequestServices, raw, cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled) return AuthenticateResult.NoResult();

        if (result.IsFailure)
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.OpaqueCredentialRejected(_log, kind.Credential, result.FailureReason().Message);
            return AuthenticateResult.Fail(new UnsuccessfulResultException(result.WithoutValue()));
        }

        if (!result.HasSucceeded(out var resultValue) || resultValue is not { IsValid: true } validation)
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.OpaqueCredentialRejected(_log, kind.Credential, "not recognised, revoked or expired");
            return AuthenticateResult.Fail("API key is not valid.");
        }

        var acting = await ResolveActingAs(validation.UserId, cancellationToken).ConfigureAwait(false);
        if (acting.IsCancelled) return AuthenticateResult.NoResult();

        if (!acting.HasSucceeded(out var actingValue))
            return AuthenticateResult.Fail(new UnsuccessfulResultException(acting.WithoutValue()));

        if (await Refusal(kind.Credential, kind.RequiredPermission, validation.UserId, actingValue.Permissions, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var granted = await Granted(validation.UserId, cancellationToken).ConfigureAwait(false);
        if (granted.IsCancelled) return AuthenticateResult.NoResult();

        if (!granted.HasSucceeded(out var grantedValue))
            return AuthenticateResult.Fail(new UnsuccessfulResultException(granted.WithoutValue()));

        if (grantedValue is null)
        {
            return AuthenticateResult.Fail("The key's owner's grants could not be read.");
        }

        var details = DetailClaims(kind.Credential, validation, grantedValue);
        if (details.IsCancelled) return AuthenticateResult.NoResult();

        if (!details.HasSucceeded(out var detailClaims) || detailClaims is null)
            return AuthenticateResult.Fail(new UnsuccessfulResultException(details.WithoutValue()));

        // A kind's own claims sit BESIDE sub and never replace it: an agent acts on behalf of its owner, so its sub IS that person's, and
        // every permission check and RLS predicate downstream must keep seeing the person. They say who is driving, not who is acting.
        var claims = new List<Claim> { new(ClaimDefinitions.sub.Name, validation.UserId.ToString()) };
        claims.AddRange(validation.Claims);
        claims.AddRange(actingValue.Claims);
        claims.AddRange(detailClaims);

        AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyAccepted(_log, kind.Credential, validation.Description, validation.UserId.ToString(), actingValue.Permissions.Count);

        await RecordSignIn(validation.UserId, kind.Credential).ConfigureAwait(false);
        return Success(claims);
    }

    /// <summary>
    /// Resolves the tenant the credential's owner acts in and what they may do there, as the claims a
    /// token would carry, or null to deny.
    /// </summary>
    /// <param name="userId">The owner the credential is bound to.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <remarks>
    /// <para>
    /// An opaque credential is a password for scripts: it acts as its owner in the tenant their login
    /// lands in — their default membership — exactly as a password login would, carrying that tenant
    /// and only the roles held in it (FDW-825). It used to act in no tenant at all, which under
    /// per-tenant roles holds no roles and, under row-level security, sees only shared rows.
    /// </para>
    /// <para>
    /// Every failure denies rather than authenticating with less: the permission resolver's own
    /// contract says failure means deny, and an empty permission set is indistinguishable from a
    /// legitimately unprivileged user.
    /// </para>
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ActingAs>> ResolveActingAs(Guid userId, CancellationToken cancellationToken)
    {
        var tenantResolver = _context!.RequestServices.GetService<ITenantResolver>();
        var tenantProvider = _context.RequestServices.GetService<ITenantProvider>();
        if (tenantResolver is null || tenantProvider is null)
        {
            return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.CredentialServiceNotRegistered(
                _log, tenantResolver is null ? nameof(ITenantResolver) : nameof(ITenantProvider), "opaque credential tenant"));
        }

        var tenantId = await tenantResolver.TenantFor(userId, cancellationToken).ConfigureAwait(false);
        if (tenantId.IsCancelled) return tenantId.PassUp<ActingAs>();

        if (!tenantId.HasSucceeded(out var tenantIdValue))
        {
            return tenantId.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.PermissionResolutionFailed(
                _log, userId.ToString(), tenantId.FailureReason().Message)).PassUp<ActingAs>();
        }

        var tenant = await tenantProvider.Get(tenantIdValue, cancellationToken).ConfigureAwait(false);
        if (tenant.IsCancelled) return tenant.PassUp<ActingAs>();

        if (!tenant.HasSucceeded(out var tenantValue) || tenantValue is null)
        {
            return tenant.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.PermissionResolutionFailed(
                _log, userId.ToString(), tenant.NoValueReason().Message)).PassUp<ActingAs>();
        }

        if (!tenantValue.IsActive)
            return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.KeyTenantNotActive(_log, userId.ToString(), tenantIdValue));

        var resolved = await _permissions
            .Get(userId.ToString(), tenantIdValue, orgId: null, cancellationToken)
            .ConfigureAwait(false);
        if (resolved.IsCancelled) return resolved.PassUp<ActingAs>();

        if (!resolved.HasSucceeded(out var resolvedValue) || resolvedValue is not { } authorization)
        {
            return resolved.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.PermissionResolutionFailed(
                _log, userId.ToString(), resolved.NoValueReason().Message)).PassUp<ActingAs>();
        }

        return Result<ActingAs>.Succeeded(ActingClaims(tenantIdValue, tenantValue, authorization));
    }

    // The claims an opaque credential acts with in its owner's tenant, and the permissions they carry.
    private static ActingAs ActingClaims(Guid tenantId, ITenant tenant, EffectiveAuthorization authorization)
    {
        var claims = new List<Claim> { new(ClaimDefinitions.tenantId.Name, tenantId.ToString()) };
        if (tenant.IsGlobal)
        {
            claims.Add(new Claim(ClaimDefinitions.globalTenant.Name, "true"));
        }

        claims.AddRange(authorization.Permissions.Select(p => new Claim(ClaimDefinitions.perm.Name, p)));
        claims.AddRange(authorization.RoleNames.Select(r => new Claim(ClaimDefinitions.roles.Name, r)));

        // The standard role claim beside `roles`, not instead of it: the layered settings resolve a role's override from
        // ClaimTypes.Role, so a key whose roles sit only under `roles` would never reach its role-level settings (FDW-1209).
        // Every reader that takes `roles` still finds it, and the principal-to-context mapping collects both distinctly.
        claims.AddRange(authorization.RoleNames.Select(r => new Claim(ClaimTypes.Role, r)));

        return (claims, authorization.Permissions);
    }

    /// <summary>
    /// The RFC 9396 details the credential's owner is granted: the tenant it serves, apart from the one it acts in (FDW-8366), as a
    /// <c>tenant</c> detail (FDW-9652), plus what every registered <see cref="IAuthorizationDetailSource"/> grants (FDW-9715). None when the owner states none,
    /// and a failure to refuse when the owner or a source cannot be read: the key would otherwise act without saying whom it serves. A cancelled read passes
    /// up as it is, so the scheme gives no answer rather than refusing the key (FDW-7475).
    /// </summary>
    /// <param name="userId">The owner the credential is bound to.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <remarks>
    /// A platform lookup made before the request has a caller, so it runs in the system context <see cref="AuthenticateAsync"/> holds over the
    /// whole authentication, as the tenant lookup does. The service it takes is registered by its own domain.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<AuthorizationDetail>>> Granted(Guid userId, CancellationToken cancellationToken)
    {
        var users = _context!.RequestServices.GetService<IUserConfigurationProvider>();
        if (users is null)
        {
            return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.CredentialServiceNotRegistered(_log, nameof(IUserConfigurationProvider), "API key"));
        }

        var owner = await users.Get(userId, cancellationToken).ConfigureAwait(false);
        if (owner.IsCancelled) return owner.PassUp<IReadOnlyList<AuthorizationDetail>>();

        if (!owner.HasSucceeded(out var ownerValue) || ownerValue is null)
            return owner.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.AudienceUnreadable(_log, userId.ToString(), owner.NoValueReason().Message)).PassUp<IReadOnlyList<AuthorizationDetail>>();

        // The read is the cached one, which a change to the user invalidates, so a disabled owner's keys stop working (FDW-8406).
        if (!ownerValue.IsActive)
            return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.KeyOwnerNotActive(_log, userId.ToString()));

        var granted = new List<AuthorizationDetail>();
        if (ownerValue.AudienceTenantId is { } served)
        {
            granted.Add(ServedTenant.Detail(served));
        }

        // What the host's own sources grant (FDW-9715): every registered source is asked, and one that fails refuses the key, since
        // checking the key against less than the owner is granted would let a key through on a partial answer. A cancelled read passes up as it is.
        foreach (var source in _context.RequestServices.GetServices<IAuthorizationDetailSource>())
        {
            var answered = await source.Granted(userId, cancellationToken).ConfigureAwait(false);
            if (answered.IsCancelled) return answered;
            if (answered.IsFailure)
                return answered.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.DetailSourceFailed(_log, source.GetType().Name, userId.ToString(), answered.NoValueReason().Message));
            if (!answered.HasSucceeded(out var answeredValue) || answeredValue is null)
                return Failure.From(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.DetailSourceFailed(_log, source.GetType().Name, userId.ToString(), answered.NoValueReason().Message));

            granted.AddRange(answeredValue);
        }

        return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(granted);
    }

    /// <summary>
    /// The <c>authorization_details</c> claims the key carries (FDW-9648): the details it was created with, each covered by what its owner is
    /// granted now, or everything granted when it states none.
    /// </summary>
    /// <param name="credential">The key's kind, for the log.</param>
    /// <param name="validation">What validating the key found, with its stored details.</param>
    /// <param name="granted">The details the owner is granted.</param>
    /// <returns>The claims, or the refusal of a key that states more than the owner is granted now.</returns>
    [ReturnsResultCodes(21305, 51133, 91010)]
    private Result<IReadOnlyList<Claim>> DetailClaims(string credential, ApiKeyValidation validation, IReadOnlyList<AuthorizationDetail> granted)
    {
        var carried = AuthorizationDetailsGrant.Narrow(granted, validation.AuthorizationDetails, _log);
        return carried.HasSucceeded(out var narrowed) && narrowed is not null
            ? Result<IReadOnlyList<Claim>>.Succeeded(AuthorizationDetailClaims.Claims(narrowed))
            : carried.Caused(AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyDetailsBeyondGrant(
                _log, credential, validation.Description, validation.UserId.ToString(), carried.CurrentMessage ?? string.Empty)).PassUp<IReadOnlyList<Claim>>();
    }

    /// <summary>
    /// Refuses the credential when this service requires a permission of its kind and the owner does
    /// not hold it in the tenant the credential acts in; null when the credential may authenticate.
    /// </summary>
    /// <param name="kind">The credential kind, for the log.</param>
    /// <param name="required">Which of the row's requirements applies to this kind.</param>
    /// <param name="userId">The owner.</param>
    /// <param name="held">What the owner holds there, already resolved.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <remarks>
    /// The same gate a sign-in flow applies, so an operator deciding who may use API keys decides it
    /// once per kind, and a key sees exactly what its owner would see signed in. A row that cannot be
    /// read refuses: the requirement might be there, and authenticating without knowing is the one
    /// answer that could be wrong in the unsafe direction.
    /// </remarks>
    private async Task<AuthenticateResult?> Refusal(
        string kind, Func<IApiKeyAuthenticationConfiguration, string?> required, Guid userId, IReadOnlyCollection<string> held, CancellationToken cancellationToken)
    {
        var serviceName = _scheme!.Name[ApiKeyAuthenticationType.SchemePrefix.Length..];
        var entry = await _configuration.Get(serviceName, cancellationToken).ConfigureAwait(false);
        if (entry.IsCancelled) return AuthenticateResult.NoResult();

        if (!entry.HasSucceeded(out var entryValue))
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyServiceUnreadable(_log, serviceName, entry.FailureReason().Message);
            return AuthenticateResult.Fail(new UnsuccessfulResultException(entry.WithoutValue()));
        }

        if (entryValue is not IApiKeyAuthenticationConfiguration service)
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyServiceUnreadable(_log, serviceName, "its row is not an ApiKey implementation");
            return AuthenticateResult.Fail("The API key service could not be read.");
        }

        if (required(service) is not { Length: > 0 } permission
            || held.Contains(permission, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        AuthenticationValidationLog<ApiKeyAuthenticationHandler>.ApiKeyNotPermitted(_log, kind, userId.ToString(), permission);
        return AuthenticateResult.Fail("The owner of this credential may not use it.");
    }

    // Why a key request is a sign-in (ask 4f445b8c): the log of sign-ins holds every sign-in, whether
    // a login flow issued a session or a token or a key was presented. Recorded only here, once the credential is valid, its owner's
    // permissions are resolved and the service's requirement is met, so a refused key records nothing. Once per request: the scheme can
    // be asked to authenticate more than once for one request, and that is one sign-in. A request already authenticated is not undone by
    // a failure to record it, as for a login (FDW-2729); the log of sign-ins reports the failure.
    [RunsToCompletion("The record of an accepted sign-in is kept when the request is cut off")]
    private async Task RecordSignIn(Guid userId, string credential)
    {
        if (!_context!.Items.TryAdd(SignInRecordedKey, true))
        {
            return;
        }

        var signIns = _context.RequestServices.GetService<ISignInLog>();
        if (signIns is null)
        {
            AuthenticationValidationLog<ApiKeyAuthenticationHandler>.CredentialServiceNotRegistered(_log, nameof(ISignInLog), credential);
            return;
        }

        // The sign-in is queued with who was calling, read now from the request in hand, and written after the request has gone on (FDW-9639); a row that cannot be
        // written is logged by the log of sign-ins.
        var serviceName = _scheme!.Name[ApiKeyAuthenticationType.SchemePrefix.Length..];
        await signIns.Record(new SignInEntry(userId, serviceName, credential, DateTimeOffset.UtcNow, signIns.Caller()), CancellationToken.None).ConfigureAwait(false);
    }

    private AuthenticateResult Success(IEnumerable<Claim> claims)
        => AuthenticateResult.Success(new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity(claims, _scheme!.Name)), _scheme.Name));

    /// <inheritdoc />
    public Task ChallengeAsync(AuthenticationProperties? properties)
    {
        if (_context is not null)
        {
            _context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ForbidAsync(AuthenticationProperties? properties)
    {
        if (_context is not null)
        {
            _context.Response.StatusCode = StatusCodes.Status403Forbidden;
        }

        return Task.CompletedTask;
    }
}
