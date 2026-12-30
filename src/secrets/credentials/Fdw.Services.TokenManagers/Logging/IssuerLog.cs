using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.TokenManagers.Logging;

/// <summary>
/// MessageLogging for minting tokens.
/// </summary>
/// <remarks>
/// EventId range: 11006–11013 for the log lines (band 1); the failures keep their own numbers. The token itself never appears here. It is a
/// bearer credential, and anything that reaches a log reaches whoever can read logs.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TOKENMANAGER")]
internal static partial class IssuerLog<T>
{
    /// <summary>A token was minted.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it was minted for.</param>
    /// <param name="principalId">Who it names.</param>
    /// <param name="acr">The assurance the flow reached.</param>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "Issued a token for audience '{audience}' naming principal {principalId} at assurance '{acr}'")]
    internal static partial IGenericMessage Issued(
        ILogger<T> logger, string audience, Guid principalId, string acr);

    /// <summary>The signing key was fetched.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyName">Its name in the secret manager.</param>
    [MessageLogging(EventId = 11007, Level = LogLevel.Debug,
        Message = "Loaded signing key '{keyName}'")]
    internal static partial IGenericMessage SigningKeyLoaded(
        ILogger<T> logger, string keyName);

    /// <summary>The signing key could not be parsed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyName">Its name in the secret manager.</param>
    /// <param name="exception">What the parser reported.</param>
    // Critical, not Error: Without a signing key nothing can be minted, by any flow, and no retry recovers it. The service is running and cannot do the
    // one thing it exists for.
    [MessageLogging(EventId = 91184, Level = LogLevel.Critical,
        Message = "Signing key '{keyName}' is not a readable PEM private key")]
    internal static partial IGenericMessage SigningKeyUnreadable(
        ILogger<T> logger, Exception exception, string keyName);

    /// <summary>A token is about to be minted.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it is for.</param>
    /// <param name="claimCount">How many claims it will carry.</param>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace,
        Message = "Minting a token for '{audience}' carrying {claimCount} claim(s)")]
    internal static partial IGenericMessage Minting(
        ILogger<T> logger, string audience, int claimCount);

    /// <summary>The claim types assembled for a token, ahead of minting it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it is for.</param>
    /// <param name="claimTypes">The claim type names present (values withheld — perm/roles can be
    /// read from PermissionBakingLog.BakedDetail; this exists to show the token's SHAPE, not
    /// duplicate its content).</param>
    // Why type names and not values: the values that matter (perm, roles) already have a home in
    // PermissionBakingLog.BakedDetail, closer to where they were resolved. Repeating them here
    // would drift the two lists apart the first time either changes. What this line answers that
    // nothing else does is which claim TYPES actually reached the issuer -- e.g. whether "amr" or
    // "acr" made it through from the flow, which a bare count can't show.
    [MessageLogging(EventId = 11009, Level = LogLevel.Trace,
        Message = "Token for '{audience}' carries claim types: {claimTypes}")]
    internal static partial IGenericMessage ClaimTypesAssembled(
        ILogger<T> logger, string audience, string claimTypes);

    /// <summary>The cached signing key was reused rather than refetched.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="keyName">Its name in the secret manager.</param>
    [MessageLogging(EventId = 11010, Level = LogLevel.Trace,
        Message = "Reused the cached signing key '{keyName}'")]
    internal static partial IGenericMessage SigningKeyReused(
        ILogger<T> logger, string keyName);

    /// <summary>No request was supplied.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 91181, Level = LogLevel.Error,
        Message = "A request must be supplied to issue a token")]
    internal static partial IGenericMessage RequestMissing(ILogger<T> logger);

    /// <summary>The request named no audience.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 91182, Level = LogLevel.Error,
        Message = "A token cannot be issued without an audience")]
    internal static partial IGenericMessage AudienceMissing(ILogger<T> logger);

    /// <summary>The configured issuer is not an absolute http(s) URI, so it cannot be normalised
    /// into the form the validation side declares (see IssuerName.Read).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="issuer">What was configured.</param>
    [MessageLogging(EventId = 91200, Level = LogLevel.Critical,
        Message = "Token manager's Issuer '{issuer}' is not an absolute http(s) URI, so it cannot be minted")]
    internal static partial IGenericMessage IssuerNotAbsolute(ILogger<T> logger, string issuer);

    /// <summary>Issuance configuration is being resolved for the first time this process.</summary>
    /// <param name="logger">The logger.</param>
    // Fires once per process (the resolver caches forever after) -- this is the one line that shows
    // WHEN the auth.TokenManager/auth.JwtTokenManager read actually happened, ahead of the
    // IssuanceResolved milestone that reports what it found.
    [MessageLogging(EventId = 11011, Level = LogLevel.Trace,
        Message = "Resolving issuance configuration (first use since host start)")]
    internal static partial IGenericMessage ResolvingIssuance(ILogger<T> logger);

    /// <summary>The issuance configuration was resolved.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    /// <param name="issuer">What it mints into <c>iss</c>.</param>
    [MessageLogging(EventId = 11012, Level = LogLevel.Information,
        Message = "Resolved token manager '{name}' issuing as '{issuer}'")]
    internal static partial IGenericMessage IssuanceResolved(
        ILogger<T> logger, string name, string issuer);

    /// <summary>No token manager row declares the Jwt option.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="declared">The option types that were found.</param>
    // Critical: the host is running and cannot mint, and no request will fix it.
    [MessageLogging(EventId = 91188, Level = LogLevel.Critical,
        Message = "No enabled auth.TokenManager row declares Implementation 'Jwt' (found: {declared})")]
    internal static partial IGenericMessage NoJwtTokenManager(
        ILogger<T> logger, string declared);

    /// <summary>The header named no secret manager or key.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    [MessageLogging(EventId = 91189, Level = LogLevel.Critical,
        Message = "Token manager '{name}' names no SecretManagerName/SecretKeyName, so its signing key cannot be located")]
    internal static partial IGenericMessage SigningKeyNotLocatable(
        ILogger<T> logger, string name);

    /// <summary>The typed body row was missing.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    /// <param name="reason">What the read reported.</param>
    [MessageLogging(EventId = 91190, Level = LogLevel.Critical,
        Message = "Token manager '{name}' has no readable auth.JwtTokenManager body: {reason}")]
    internal static partial IGenericMessage TypedBodyUnreadable(
        ILogger<T> logger, string name, string? reason);

    /// <summary>The typed body named no issuer.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    [MessageLogging(EventId = 91191, Level = LogLevel.Critical,
        Message = "Token manager '{name}' names no Issuer, and a token minted without one matches no validator")]
    internal static partial IGenericMessage IssuerMissing(
        ILogger<T> logger, string name);

    /// <summary>The configured lifetime was not an ISO 8601 duration.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    /// <param name="exception">What the parser reported.</param>
    /// <param name="value">What was configured.</param>
    [MessageLogging(EventId = 91192, Level = LogLevel.Critical,
        Message = "Token manager '{name}' has AccessTokenLifetime '{value}', which is not an ISO 8601 duration")]
    internal static partial IGenericMessage LifetimeUnreadable(
        ILogger<T> logger, Exception exception, string name, string value);

    /// <summary>No lifetime was configured.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The token manager row's name.</param>
    [MessageLogging(EventId = 91194, Level = LogLevel.Critical,
        Message = "Token manager '{name}' names no AccessTokenLifetime, and a token with no expiry never stops being usable")]
    internal static partial IGenericMessage LifetimeMissing(
        ILogger<T> logger, string name);

    /// <summary>The token manager headers could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">What the read reported.</param>
    [MessageLogging(EventId = 91193, Level = LogLevel.Critical,
        Message = "Could not read auth.TokenManager rows: {reason}")]
    internal static partial IGenericMessage HeadersUnreadable(
        ILogger<T> logger, string? reason);

    /// <summary>A token's expiry was brought forward to when its claims stop being true.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it is for.</param>
    /// <param name="principalId">Who it names.</param>
    /// <param name="configured">The expiry the configured lifetime gave.</param>
    /// <param name="validUntil">When the claims stop being true, now the expiry.</param>
    [MessageLogging(EventId = 11013, Level = LogLevel.Debug,
        Message = "Token for '{audience}' naming principal {principalId} expires at {validUntil} instead of {configured}: its claims stop being true then")]
    internal static partial IGenericMessage ExpiryCapped(
        ILogger<T> logger, string audience, Guid principalId, DateTimeOffset configured, DateTimeOffset validUntil);

    /// <summary>The claims a token would carry stopped being true before it could be minted.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it was for.</param>
    /// <param name="principalId">Who it would name.</param>
    /// <param name="validUntil">When the claims stopped being true.</param>
    // Warning, not Error: nothing is broken. A role assignment expired between resolving permissions
    // and minting, and the caller signs in again to get a token for what it holds now.
    [MessageLogging(EventId = 51210, Level = LogLevel.Warning,
        Message = "Refused to mint a token for '{audience}' naming principal {principalId}: its claims stopped being true at {validUntil}")]
    internal static partial IGenericMessage ClaimsAlreadyExpired(
        ILogger<T> logger, string audience, Guid principalId, DateTimeOffset validUntil);

    /// <summary>The authorization details a token was to carry are not each one JSON object (FDW-9648).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="audience">Who it was for.</param>
    /// <param name="reason">What is wrong with them.</param>
    // Error: the runner and the session write these values, so one that cannot be read is a defect, and a token carrying them as strings
    // would look to a resource server like a token with no details.
    [MessageLogging(EventId = 91211, Level = LogLevel.Error,
        Message = "Refused to mint a token for '{audience}': its authorization_details are not each one JSON object ({reason})")]
    internal static partial IGenericMessage AuthorizationDetailsUnreadable(ILogger<T> logger, string audience, string reason);
}
