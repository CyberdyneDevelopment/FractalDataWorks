using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// MessageLogging for the inbound-token validation domain — the declaration of authentication
/// services, the schemes they register, and the per-request routing between them.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHVALIDATION")]
public static partial class AuthenticationValidationLog<T>
{
    /// <summary>Logs an AuthenticationServices entry that names no mechanism.</summary>
    [MessageLogging(EventId = 71100, Level = LogLevel.Error,
        Message = "Authentication service at '{sectionPath}' declares no Implementation. Set it to a REGISTERED member of AuthenticationServiceTypes - 'OpenIddict' for tokens this host issues, 'JwtBearer' for tokens a remote authority issues. A value that is not a registered member registers no scheme at all, and every request then falls through to UnmatchedIssuerHandler")]
    public static partial IGenericMessage EntryMissingImplementation(ILogger<T> logger, string sectionPath);

    /// <summary>Logs an enabled AuthenticationServices entry with no name.</summary>
    [MessageLogging(EventId = 61101, Level = LogLevel.Error,
        Message = "Authentication service at '{sectionPath}' declares no Name. Set Name to a unique label for this issuer - it becomes the ASP.NET scheme name and the identifier in every routing and rejection log line")]
    public static partial IGenericMessage EntryMissingName(ILogger<T> logger, string sectionPath);

    /// <summary>Logs an enabled AuthenticationServices entry with no authority.</summary>
    [MessageLogging(EventId = 61102, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' declares no Authority. Set Authority to the absolute issuer URL its tokens carry in their 'iss' claim - this host's own authority for OpenIddict, or the remote authority for JwtBearer (e.g. https://login.example.dev/application/o/{{slug}}/). There is NO default: without it no scheme is registered and every token from this issuer is rejected. The trailing slash is compared literally - take the value from the issuer's own /.well-known/openid-configuration rather than typing it")]
    public static partial IGenericMessage EntryMissingAuthority(ILogger<T> logger, string serviceName);

    /// <summary>Logs an authority that is not an absolute http(s) URL.</summary>
    [MessageLogging(EventId = 61103, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' declares Authority '{authority}', which is not an absolute http(s) URL. It must be the full issuer URL including scheme - https://host/path, not a host name, a relative path, or a bare name")]
    public static partial IGenericMessage AuthorityNotAbsolute(ILogger<T> logger, string serviceName, string authority);

    /// <summary>Logs a JwtBearer entry with no audience.</summary>
    [MessageLogging(EventId = 61104, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' declares no Audience. Set Audience to the value this host's tokens carry in their 'aud' claim - decode a real token and read it rather than assuming, since a token minted for an application carries the client id while one minted for an exposed API carries that API's identifier. Without it, the roles below would be conferred on EVERY token this issuer mints, for any audience")]
    public static partial IGenericMessage JwtBearerMissingAudience(ILogger<T> logger, string serviceName);

    /// <summary>Logs a JwtBearer entry with no roles.</summary>
    [MessageLogging(EventId = 61105, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' declares no Roles. Set Roles to the local role names a caller from this issuer receives - they must exist in authz.Role, and their permissions are what every role-gated endpoint checks. Registration is refused rather than authenticating a caller into nothing: with no roles the caller would pass authentication and be denied by every route it reaches")]
    public static partial IGenericMessage JwtBearerMissingRoles(ILogger<T> logger, string serviceName);

    /// <summary>Logs a host that registered a validation mechanism but declared no authentication services.</summary>
    [MessageLogging(EventId = 61106, Level = LogLevel.Error,
        Message = "No enabled entries in '{sectionName}'. This host registered a token-validation mechanism and declared no issuer for it to trust, so it accepts no tokens at all. Add at least one entry naming a Implementation and an Authority, and confirm its Enabled flag is set - a declared-but-disabled entry reads as absent here")]
    public static partial IGenericMessage NoAuthenticationServicesDeclared(ILogger<T> logger, string sectionName);

    /// <summary>Logs a mechanism that returned success without producing a scheme binding.</summary>
    [MessageLogging(EventId = 71107, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' ({mechanism}) reported success without producing a scheme binding")]
    public static partial IGenericMessage SchemeNotProduced(ILogger<T> logger, string serviceName, string mechanism);

    /// <summary>Logs a declared authentication service whose Implementation names no registered option.</summary>
    [MessageLogging(EventId = 61108, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' names Implementation '{implementation}', and no option is registered under that name. The row was read and composed; what is missing is the package that declares that implementation, so either the name is misspelled or this host does not reference it")]
    public static partial IGenericMessage NoOptionForImplementation(ILogger<T> logger, string serviceName, string implementation);

    /// <summary>Logs a validated token that carried no claims identity.</summary>
    [MessageLogging(EventId = 71109, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' validated a token that produced no claims identity")]
    public static partial IGenericMessage ValidatedTokenHasNoIdentity(ILogger<T> logger, string serviceName);

    /// <summary>Logs declared roles that could not be expanded to permissions.</summary>
    [MessageLogging(EventId = 61110, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' could not resolve its declared roles '{roles}' to permissions: {reason}. Each name must match a row in authz.Role, and that role needs grants in authz.RolePermission - a role that exists with no grants resolves to an empty permission set and authorises nothing")]
    public static partial IGenericMessage DeclaredRolesNotResolved(ILogger<T> logger, string serviceName, string roles, string reason);

    /// <summary>Logs a bearer token whose issuer no authentication service declared.</summary>
    [MessageLogging(EventId = 51100, Level = LogLevel.Warning,
        Message = "No authentication service declares issuer '{issuer}' (declared: {declaredIssuers}); rejecting {path}")]
    public static partial IGenericMessage IssuerNotDeclared(ILogger<T> logger, string issuer, string declaredIssuers, string path);

    /// <summary>Logs a request carrying no readable bearer token.</summary>
    [MessageLogging(EventId = 11100, Level = LogLevel.Debug,
        Message = "No readable bearer token on {path}; no authentication scheme can be selected")]
    public static partial IGenericMessage NoReadableBearerToken(ILogger<T> logger, string path);

    /// <summary>Logs an entry that is present but disabled.</summary>
    [MessageLogging(EventId = 11101, Level = LogLevel.Debug,
        Message = "Authentication service '{serviceName}' ({mechanism}) is declared but not enabled")]
    public static partial IGenericMessage EntryDisabled(ILogger<T> logger, string serviceName, string mechanism);

    /// <summary>Logs a scheme registered for one declared authentication service.</summary>
    [MessageLogging(EventId = 11501, Level = LogLevel.Information,
        Message = "Authentication service '{serviceName}' ({mechanism}) validates issuer '{issuer}' on scheme '{schemeName}'")]
    public static partial IGenericMessage SchemeRegistered(ILogger<T> logger, string serviceName, string mechanism, string schemeName, string issuer);

    /// <summary>Logs the routing registration once every mechanism has contributed its schemes.</summary>
    [MessageLogging(EventId = 11502, Level = LogLevel.Information,
        Message = "Routing {bindingCount} trusted issuer(s) through the '{selectorScheme}' policy scheme")]
    public static partial IGenericMessage RoutingRegistered(ILogger<T> logger, int bindingCount, string selectorScheme);

    /// <summary>Logs the scheme a request was routed to.</summary>
    [MessageLogging(EventId = 11102, Level = LogLevel.Debug,
        Message = "Issuer '{issuer}' routed to scheme '{schemeName}' (authentication service '{serviceName}')")]
    public static partial IGenericMessage IssuerRouted(ILogger<T> logger, string issuer, string schemeName, string serviceName);

    /// <summary>Logs the roles and permissions conferred on a validated external token.</summary>
    [MessageLogging(EventId = 11503, Level = LogLevel.Information,
        Message = "Authentication service '{serviceName}' conferred {roleCount} role(s) and {permissionCount} permission(s) on subject '{subject}'")]
    public static partial IGenericMessage DeclaredRolesConferred(ILogger<T> logger, string serviceName, int roleCount, int permissionCount, string subject);

    /// <summary>Logs the platform claims a validated external token carried and had removed.</summary>
    [MessageLogging(EventId = 31103, Level = LogLevel.Warning,
        Message = "A token accepted by authentication service '{serviceName}' for subject '{subject}' carried platform claims its entry does not accept; removed: [{claimTypes}]")]
    public static partial IGenericMessage ForeignPlatformClaimsRemoved(ILogger<T> logger, string serviceName, string? subject, string claimTypes);

    /// <summary>Logs a JwtBearer entry that does not say which platform claims it accepts.</summary>
    [MessageLogging(EventId = 61129, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' declares no AcceptedClaims. Set AcceptedClaims to the platform claims this issuer's tokens may carry onto the caller, separated by commas (for example 'roles'), or to 'none' for an issuer trusted for none of them. Nothing is assumed in either direction.")]
    public static partial IGenericMessage JwtBearerMissingAcceptedClaims(ILogger<T> logger, string serviceName);

    /// <summary>Logs a JwtBearer entry that accepts a claim the platform does not define.</summary>
    [MessageLogging(EventId = 61130, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' accepts claim '{claim}', which is not a platform claim. Known claims: {known}. Use one of them, or 'none'.")]
    public static partial IGenericMessage JwtBearerAcceptedClaimUnknown(ILogger<T> logger, string serviceName, string claim, string known);

    /// <summary>Logs a JwtBearer entry that accepts a claim only the platform may state about a session.</summary>
    [MessageLogging(EventId = 61131, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' accepts claim '{claim}', which is the platform's statement about a session it created. A token from another issuer cannot carry it; remove it from AcceptedClaims.")]
    public static partial IGenericMessage JwtBearerAcceptedClaimSessionBound(ILogger<T> logger, string serviceName, string claim);

    /// <summary>Logs a bearer token whose payload segment could not be read.</summary>
    [MessageLogging(EventId = 11103, Level = LogLevel.Debug,
        Message = "The bearer token on {path} has an unreadable payload; no issuer to select a scheme by")]
    public static partial IGenericMessage BearerTokenPayloadUnreadable(ILogger<T> logger, System.Exception exception, string path);

    /// <summary>Logs an OpenIddict host whose server options carry no issuer.</summary>
    [MessageLogging(EventId = 71111, Level = LogLevel.Error,
        Message = "OpenIddict stamped no issuer on its server options; there is nothing to match this host's declared authority against")]
    public static partial IGenericMessage OpenIddictIssuerNotStamped(ILogger<T> logger);

    /// <summary>Logs a declared authority that does not match the issuer OpenIddict stamps on its tokens.</summary>
    [MessageLogging(EventId = 71112, Level = LogLevel.Error,
        Message = "Authentication service '{serviceName}' declares authority '{declared}', but OpenIddict stamps issuer '{stamped}' — every token this host issues would route to no scheme")]
    public static partial IGenericMessage OpenIddictIssuerMismatch(ILogger<T> logger, string serviceName, string declared, string stamped);

    /// <summary>Logs a host that carries the validation domain with no mechanism registered in it.</summary>
    [MessageLogging(EventId = 11104, Level = LogLevel.Debug,
        Message = "No token-validation mechanism is registered; this host validates no tokens of its own")]
    public static partial IGenericMessage NoMechanismsRegistered(ILogger<T> logger);

    /// <summary>The signing key this host validates its own tokens with could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="serviceName">The entry whose scheme needed it.</param>
    // Why Error and why registration fails on it: a scheme that cannot check a signature refuses
    // every token it exists to accept. Failing here stops the host with the cause named, rather
    // than starting one that 401s everything and says nothing about why.
    [MessageLogging(EventId = 61113, Level = LogLevel.Error,
        Message = "No local signing key is available for '{serviceName}', so its tokens cannot be validated")]
    public static partial IGenericMessage LocalSigningKeyUnavailable(ILogger<T> logger, string serviceName);

    /// <summary>Logs a LocalKey entry that declared no audience.</summary>
    // Separate from JwtBearerMissingAudience so the message can say what a LocalKey audience is
    // for. Here it is what this host mints into its own tokens, not a value agreed with a remote
    // issuer, so the thing to go change is the flow rather than the provider registration.
    [MessageLogging(EventId = 61114, Level = LogLevel.Error,
        Message = "LocalKey authentication service '{serviceName}' declares no Audience. Set it to the audience this host's flows mint - a token is only accepted for the audience it names, so a mismatch rejects every token this host issued")]
    public static partial IGenericMessage LocalKeyMissingAudience(ILogger<T> logger, string serviceName);

    // Why an error and not a skip: the domain provider dispatches by the kind the domain row names,
    // so a provider only ever sees rows of its own kind. Another kind arriving means the registry
    // sent the row to the wrong provider, and silently dropping it would hide that.
    [MessageLogging(EventId = 71115, Level = LogLevel.Error,
        Message = "Expected a {expected} configuration but the row read as '{actual}'. The domain provider dispatched this row to the wrong implementation provider")]
    public static partial IGenericMessage ImplementationKindMismatch(ILogger<T> logger, string expected, string actual);

    [MessageLogging(EventId = 71116, Level = LogLevel.Error,
        Message = "LocalKey authentication service '{serviceName}' could not be read, so its scheme validates with no key and no issuer and every token it is handed will be refused")]
    public static partial IGenericMessage LocalKeyEntryUnreadable(ILogger<T> logger, string serviceName);

    /// <summary>Logs a JwtBearer entry whose row could not be read.</summary>
    [MessageLogging(EventId = 71119, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' could not be read, so its scheme validates with no issuer and no audience and every token it is handed will be refused")]
    public static partial IGenericMessage JwtBearerEntryUnreadable(ILogger<T> logger, string serviceName);

    /// <summary>Logs an issuer that published an OpenID document carrying no signing keys.</summary>
    [MessageLogging(EventId = 71120, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' read the OpenID configuration at '{issuer}' and it published no signing keys, so no token from that issuer can have its signature checked")]
    public static partial IGenericMessage JwtBearerNoSigningKeys(ILogger<T> logger, string serviceName, string issuer);

    /// <summary>Logs an issuer whose OpenID document could not be fetched.</summary>
    [MessageLogging(EventId = 71121, Level = LogLevel.Error,
        Message = "JwtBearer authentication service '{serviceName}' could not reach the OpenID configuration at '{issuer}': {reason}. The keys are the issuer's to publish, so this is a failure to read them rather than a token that was refused")]
    public static partial IGenericMessage JwtBearerKeysUnreachable(ILogger<T> logger, string serviceName, string issuer, string reason);

    // Why the reason is carried rather than summarised: IDX codes name exactly which check failed -
    // issuer, audience, lifetime, signature - and a reader who cannot see which one is left guessing
    // at the same four possibilities every time.
    [MessageLogging(EventId = 51117, Level = LogLevel.Information,
        Message = "Token for authentication service '{serviceName}' was rejected: {reason}")]
    public static partial IGenericMessage TokenRejected(ILogger<T> logger, string serviceName, string reason);

    /// <summary>Logs a token the validator rejected without the exception that says which check failed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="serviceName">The authentication service that validated the token.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 51132, Level = LogLevel.Warning,
        Message = "Token for authentication service '{serviceName}' was rejected, and the token validator gave no exception to say which check failed")]
    public static partial IGenericMessage TokenRejectedWithoutReason(ILogger<T> logger, string serviceName);

    [MessageLogging(EventId = 11504, Level = LogLevel.Debug,
        Message = "Token for authentication service '{serviceName}' accepted for principal '{subject}'")]
    public static partial IGenericMessage TokenAccepted(ILogger<T> logger, string serviceName, string subject);

    /// <summary>Logged when a request with no Authorization header is routed by its session cookie (FDW-903).</summary>
    [MessageLogging(EventId = 11500, Level = LogLevel.Debug,
        Message = "Session cookie '{cookieName}' routed to scheme '{schemeName}' for path '{path}'")]
    public static partial IGenericMessage SessionCookieRouted(ILogger<T> logger, string cookieName, string schemeName, string path);

    /// <summary>Logged when a request carries the cookies of more than one session service (FDW-903).</summary>
    [MessageLogging(EventId = 51500, Level = LogLevel.Warning,
        Message = "Request to '{path}' carries cookies for more than one session service ({cookieNames}). None is chosen: which service the caller meant cannot be told from the request, so it is refused. Each Session service must declare a distinct CookieName, and a browser should hold only one")]
    public static partial IGenericMessage SessionCookiesAmbiguous(ILogger<T> logger, string path, string cookieNames);

    /// <summary>Logged when an opaque (non-JWT) bearer credential is routed to the API-key scheme.</summary>
    [MessageLogging(EventId = 11505, Level = LogLevel.Debug,
        Message = "Opaque (non-JWT) bearer credential routed to the API key scheme for path '{path}'")]
    public static partial IGenericMessage OpaqueCredentialRouted(ILogger<T> logger, string path);

    /// <summary>Logged when an API key of any kind is accepted (FDW-8372): its kind's credential, how it is told, its owner and what it holds.</summary>
    [MessageLogging(EventId = 11506, Level = LogLevel.Information,
        Message = "API key accepted ({credential} '{description}') acting as user '{userId}' with {permissionCount} permission(s)")]
    public static partial IGenericMessage ApiKeyAccepted(ILogger<T> logger, string credential, string description, string userId, int permissionCount);

    /// <summary>Logged when an opaque credential is rejected.</summary>
    [MessageLogging(EventId = 71125, Level = LogLevel.Warning,
        Message = "Opaque credential rejected ({kind}): {reason}")]
    public static partial IGenericMessage OpaqueCredentialRejected(ILogger<T> logger, string kind, string reason);

    /// <summary>Logged when the service a credential kind needs is not registered.</summary>
    [MessageLogging(EventId = 71126, Level = LogLevel.Error,
        Message = "{serviceName} is not registered, so a {kind} credential cannot be validated")]
    public static partial IGenericMessage CredentialServiceNotRegistered(ILogger<T> logger, string serviceName, string kind);

    /// <summary>
    /// Logged when an API key kind cannot read its own credential format (FDW-8372): its service could not read its configuration (the
    /// service logs why), and the key is refused.
    /// </summary>
    [MessageLogging(EventId = 71128, Level = LogLevel.Error,
        Message = "The {credential} kind could not read its credential format, so the API key is refused")]
    public static partial IGenericMessage CredentialKindUnresolved(ILogger<T> logger, string credential);

    /// <summary>Logged when a host takes API keys and nothing registered the users domain's provider, which every key's owner is read with (FDW-8366). The host does not start.</summary>
    [MessageLogging(EventId = 61134, Level = LogLevel.Critical,
        Message = "API keys are registered but nothing registered IUserConfigurationProvider, which each key's owner is read with for its audience; register the users domain (Fdw.Services.Users, UserServiceTypes), or skip the API key type; the host does not start",
        ClientMessage = "API keys need the users domain to be registered, and it is not")]
    public static partial IGenericMessage UsersProviderNotRegistered(ILogger<T> logger);

    /// <summary>Logged when a host takes API keys and nothing registered the context accessor, which the owner is read in the system's own context with (FDW-8366). The host does not start.</summary>
    [MessageLogging(EventId = 61135, Level = LogLevel.Critical,
        Message = "API keys are registered but nothing registered IAuthenticationContextAccessor, which a key's owner is read in the system's own context with; register the users domain (Fdw.Services.Users, UserServiceTypes), which registers it, or skip the API key type; the host does not start",
        ClientMessage = "API keys need the authentication context accessor to be registered, and it is not")]
    public static partial IGenericMessage ContextAccessorNotRegistered(ILogger<T> logger);

    /// <summary>Logged when the owner of an API key cannot be read (FDW-8366), so whom it serves is unknown and the key is refused.</summary>
    [MessageLogging(EventId = 71129, Level = LogLevel.Error,
        Message = "The owner '{userId}' of an API key could not be read, so its audience is unknown and the key is refused: {reason}")]
    public static partial IGenericMessage AudienceUnreadable(ILogger<T> logger, string userId, string reason);

    /// <summary>Logged when an API key is refused because its owner is not active (FDW-8406).</summary>
    [MessageLogging(EventId = 71132, Level = LogLevel.Warning,
        Message = "An API key of user '{userId}' is refused: the user is not active")]
    public static partial IGenericMessage KeyOwnerNotActive(ILogger<T> logger, string userId);

    /// <summary>Logged when an API key is refused because the tenant it acts in is not active (FDW-8406).</summary>
    [MessageLogging(EventId = 71133, Level = LogLevel.Warning,
        Message = "An API key of user '{userId}' is refused: the tenant '{tenantId}' it acts in is not active")]
    public static partial IGenericMessage KeyTenantNotActive(ILogger<T> logger, string userId, Guid tenantId);

    /// <summary>Logged when no API key kind recognises a presented key (FDW-8372): it is no kind this host holds, and it is refused.</summary>
    [MessageLogging(EventId = 61132, Level = LogLevel.Warning,
        Message = "No API key kind recognises the presented key ({kinds} were asked), so it is refused")]
    public static partial IGenericMessage ApiKeyKindNotRecognised(ILogger<T> logger, string kinds);

    /// <summary>Logged when more than one API key kind recognises a presented key (FDW-8372): their formats overlap, and it is refused rather than guessed.</summary>
    [MessageLogging(EventId = 61133, Level = LogLevel.Error,
        Message = "The API key kinds {kinds} each recognise the presented key, so their formats overlap and it is refused")]
    public static partial IGenericMessage ApiKeyKindAmbiguous(ILogger<T> logger, string kinds);

    /// <summary>Logged when permission resolution fails for an authenticated credential.</summary>
    [MessageLogging(EventId = 71127, Level = LogLevel.Error,
        Message = "Permission resolution failed for user '{userId}': {reason}. Failing closed.")]
    public static partial IGenericMessage PermissionResolutionFailed(ILogger<T> logger, string userId, string reason);

    /// <summary>Logged when an API key's owner lacks the permission its kind requires (FDW-910).</summary>
    // Warning, not Error: the handler refused exactly as configured -- an operator limited this kind
    // of credential to some users, and this owner is not one of them.
    [MessageLogging(EventId = 101501, Level = LogLevel.Warning,
        Message = "A {kind} owned by user '{userId}' was refused: the owner does not hold '{permission}', which this API key service requires of that kind")]
    public static partial IGenericMessage ApiKeyNotPermitted(ILogger<T> logger, string kind, string userId, string permission);


    /// <summary>Logged when the ApiKey service row a scheme was taken for cannot be read (FDW-910).</summary>
    [MessageLogging(EventId = 61500, Level = LogLevel.Error,
        Message = "API key service '{serviceName}' could not be read, so no key is accepted by it: {reason}")]
    public static partial IGenericMessage ApiKeyServiceUnreadable(ILogger<T> logger, string serviceName, string reason);

    /// <summary>
    /// Logged when an API key's stored authorization details ask for more than its owner is granted now (FDW-9648): the owner's grant shrank
    /// since the key was made, and the key is refused rather than carrying less than it states.
    /// </summary>
    [MessageLogging(EventId = 51133, Level = LogLevel.Warning,
        Message = "The {credential} '{description}' of '{userId}' states authorization details its owner is not granted now, and is refused: {reason}",
        ClientMessage = "This key states authorization details its owner is no longer granted")]
    public static partial IGenericMessage ApiKeyDetailsBeyondGrant(ILogger<T> logger, string credential, string description, string userId, string reason);

    /// <summary>
    /// Logged when a source of authorization details cannot say what an API key's owner is granted (FDW-9715): the key would be checked
    /// against less than its owner holds, so it is refused.
    /// </summary>
    [MessageLogging(EventId = 51335, Level = LogLevel.Error,
        Message = "The authorization detail source '{source}' could not read what '{userId}' is granted, so the API key is refused: {reason}",
        ClientMessage = "This key's authorization details could not be checked, so the key is refused")]
    public static partial IGenericMessage DetailSourceFailed(ILogger<T> logger, string source, string userId, string reason);
}
