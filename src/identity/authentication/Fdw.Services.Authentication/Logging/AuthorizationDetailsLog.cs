using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Logging;

/// <summary>
/// RFC 9396 authorization details that cannot be read (FDW-9647) or granted (FDW-9648), and RFC 8707 resources a sign-in does not mint for. Each
/// is the RFC's error (RFC 9396 section 5 <c>invalid_authorization_details</c>, RFC 8707 section 2 <c>invalid_target</c>): what was sent is
/// wrong, so the caller is told which detail or resource and why.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION")]
internal static partial class AuthorizationDetailsLog<T>
{
    /// <summary>Logs authorization details that are not a JSON array of objects.</summary>
    [MessageLogging(EventId = 21300, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: authorization_details is not a JSON array of objects ({reason})",
        ClientMessage = "invalid_authorization_details: authorization_details must be a JSON array of objects ({reason})")]
    internal static partial IGenericMessage NotAnArray(ILogger<T> logger, string reason);

    /// <summary>Logs a detail with no <c>type</c>.</summary>
    [MessageLogging(EventId = 21301, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: detail {index} states no type",
        ClientMessage = "invalid_authorization_details: detail {index} states no type")]
    internal static partial IGenericMessage TypeMissing(ILogger<T> logger, int index);

    /// <summary>Logs a detail whose type is not declared.</summary>
    [MessageLogging(EventId = 21302, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: detail {index} is of type '{type}', which is not one of the declared types ({known})",
        ClientMessage = "invalid_authorization_details: detail {index} is of type '{type}', which is not one of the declared types ({known})")]
    internal static partial IGenericMessage TypeUnknown(ILogger<T> logger, int index, string type, string known);

    /// <summary>Logs a detail carrying a field its type does not use, or a member that is not a list of strings.</summary>
    [MessageLogging(EventId = 21303, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: detail {index} of type '{type}' carries '{field}', which its type does not take",
        ClientMessage = "invalid_authorization_details: detail {index} of type '{type}' carries '{field}', which its type does not take")]
    internal static partial IGenericMessage FieldNotTaken(ILogger<T> logger, int index, string type, string field);

    /// <summary>Logs a detail missing a field its type requires.</summary>
    [MessageLogging(EventId = 21304, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: detail {index} of type '{type}' carries no '{field}', which its type requires",
        ClientMessage = "invalid_authorization_details: detail {index} of type '{type}' carries no '{field}', which its type requires")]
    internal static partial IGenericMessage FieldMissing(ILogger<T> logger, int index, string type, string field);

    /// <summary>Logs an asked-for detail that no detail the caller is granted covers (FDW-9648).</summary>
    [MessageLogging(EventId = 21305, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: detail {index} of type '{type}' asks for more than the caller is granted",
        ClientMessage = "invalid_authorization_details: detail {index} of type '{type}' asks for more than the caller is granted")]
    internal static partial IGenericMessage BeyondGrant(ILogger<T> logger, int index, string type);

    /// <summary>Logs a resource the sign-in does not mint tokens for (FDW-9648).</summary>
    [MessageLogging(EventId = 21306, Level = LogLevel.Warning,
        Message = "invalid_target: resource '{resource}' is not one flow '{flowName}' mints tokens for ({audiences})",
        ClientMessage = "invalid_target: resource '{resource}' is not one this sign-in mints tokens for")]
    internal static partial IGenericMessage TargetNotMinted(ILogger<T> logger, string resource, string flowName, string audiences);

    /// <summary>Logs the details a token or principal carries, on the ordinary path.</summary>
    [MessageLogging(EventId = 21307, Level = LogLevel.Trace,
        Message = "Carrying {count} authorization details ({asked} asked for, {granted} granted)")]
    internal static partial IGenericMessage Carrying(ILogger<T> logger, int count, int asked, int granted);

    /// <summary>Logs a principal whose tenant details do not state one tenant id it serves (FDW-9652).</summary>
    [MessageLogging(EventId = 21308, Level = LogLevel.Warning,
        Message = "invalid_authorization_details: the tenant details state '{tenants}', which is not one tenant id the credential serves",
        ClientMessage = "invalid_authorization_details: the credential's tenant details do not state one tenant it serves")]
    internal static partial IGenericMessage ServedTenantUnreadable(ILogger<T> logger, string tenants);
}
