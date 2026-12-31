using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints.Logging;

/// <summary>
/// MessageLogging for the managed identity endpoints.
/// </summary>
/// <remarks>
/// EventIds are categorized numbers (<c>Category = Id / 10000</c>) in this package's open band. No
/// method here takes a token or a credential — a verification result is reported by issuer, audience,
/// scopes and expiry, none of which can be used to impersonate the service.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("IDENTITYAPI")]
public static partial class IdentityEndpointLog<T>
{
    /// <summary>Logs that the configured identities were listed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many identities were returned.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace, Message = "Listed {count} configured identities")]
    public static partial IGenericMessage IdentitiesListed(ILogger<T> logger, int count);

    /// <summary>Logs that the available mechanisms were listed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many mechanisms are registered.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace, Message = "Listed {count} registered identity mechanisms")]
    public static partial IGenericMessage MechanismsListed(ILogger<T> logger, int count);

    /// <summary>Logs that a verification is starting.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The identity being verified.</param>
    /// <param name="audience">The audience being requested.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug, Message = "Verifying identity '{name}' against audience '{audience}'")]
    public static partial IGenericMessage VerifyingIdentity(ILogger<T> logger, string name, string audience);

    /// <summary>Logs that an identity proved itself.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The identity that was verified.</param>
    /// <param name="issuer">The issuer that answered.</param>
    /// <param name="audience">The audience the token was issued for.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information, Message = "Identity '{name}' verified against '{issuer}' for audience '{audience}'")]
    public static partial IGenericMessage IdentityVerified(ILogger<T> logger, string name, string issuer, string audience);

    /// <summary>Logs that an identity could not prove itself.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The identity that failed.</param>
    /// <param name="audience">The audience that was requested.</param>
    /// <param name="reason">The structured reason from the domain.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 71000, Level = LogLevel.Warning, Message = "Identity '{name}' could not obtain a token for audience '{audience}': {reason}")]
    public static partial IGenericMessage IdentityVerificationFailed(ILogger<T> logger, string name, string audience, string? reason);

    /// <summary>Logs that a verification request omitted a value it cannot run without.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="property">The property that was not supplied.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "Identity verification request is missing '{property}'")]
    public static partial IGenericMessage VerifyRequestIncomplete(ILogger<T> logger, string property);

    /// <summary>Logs that a create request omitted a value the identity cannot be built without.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The identity being created.</param>
    /// <param name="property">The property that was not supplied.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 21001, Level = LogLevel.Warning, Message = "Create request for identity '{name}' is missing '{property}'")]
    public static partial IGenericMessage CreateRequestIncomplete(ILogger<T> logger, string name, string property);

    /// <summary>Logs that an identity was created.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The identity created.</param>
    /// <param name="mechanism">The mechanism backing it.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information, Message = "Identity '{name}' created, backed by '{mechanism}'")]
    public static partial IGenericMessage IdentityCreated(ILogger<T> logger, string name, string mechanism);

    /// <summary>Logs that an identity route was refused: the caller reaches no tenant's identities.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 100020, Level = LogLevel.Warning, Message = "The request was refused: the caller reaches no tenant's identities", ClientMessage = "You do not reach the identities of any tenant")]
    public static partial IGenericMessage CallerReachesNoIdentity(ILogger<T> logger);

    /// <summary>Logs that no identity of a name is held by a tenant the caller reaches (one that is not here at all, or one of another tenant, answers the same).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The name that was asked for.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "Identity '{name}' was not found", ClientMessage = "The identity was not found")]
    public static partial IGenericMessage IdentityNotInReach(ILogger<T> logger, string name);
}
