using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The check of a request's declared targets against the token's RFC 9396 <c>authorization_details</c> (FDW-9650): what it checked, each refusal
/// (in the forbidden band, so a 403), and each declaration that stops the host at registration.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHTARGET")]
public static partial class AuthorizationTargetLog<T>
{
    /// <summary>Logs the targets a call's request declares, before they are checked.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Checking the authorization_details of the call to {route} against its targets: {targets}")]
    public static partial IGenericMessage Checking(ILogger<T> logger, string route, string targets);

    /// <summary>Logs a call whose every declared target a detail of its type reaches.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug,
        Message = "The authorization_details of the call to {route} reach all {count} of its target(s)")]
    public static partial IGenericMessage Reached(ILogger<T> logger, string route, int count);

    /// <summary>
    /// Logs a call whose route admits anonymous calls for the verb served, so its declared targets are not held (FDW-9803): an anonymous route lets
    /// anybody in, a caller with no credential included, so there is nothing to hold a caller to.
    /// </summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information,
        Message = "The call to {route} is not checked against its targets ({targets}): the route admits anonymous calls for this verb")]
    public static partial IGenericMessage AnonymousRoute(ILogger<T> logger, string route, string targets);

    /// <summary>Logs a call refused because its token carries no <c>authorization_details</c> while its request declares a target.</summary>
    [MessageLogging(EventId = 101001, Level = LogLevel.Warning,
        Message = "Refused {route}: it acts on {type} '{target}' and the token carries no authorization_details (reference '{referenceId}')",
        ClientMessage = "This call acts on {type} '{target}', and your token carries no authorization_details, so nothing grants it.")]
    public static partial IGenericMessage NoDetails(ILogger<T> logger, string route, string type, string target, string referenceId);

    /// <summary>Logs a call refused because no detail of the declared type reaches one of its targets.</summary>
    [MessageLogging(EventId = 101002, Level = LogLevel.Warning,
        Message = "Refused {route}: no authorization detail of type '{type}' in the token reaches its target '{target}' (reference '{referenceId}')",
        ClientMessage = "This call acts on {type} '{target}', which no authorization detail of type '{type}' in your token reaches.")]
    public static partial IGenericMessage NotReached(ILogger<T> logger, string route, string type, string target, string referenceId);

    /// <summary>Logs a call refused because its request leaves a declared target empty.</summary>
    [MessageLogging(EventId = 101003, Level = LogLevel.Warning,
        Message = "Refused {route}: '{property}' holds the {type} it acts on and states none (reference '{referenceId}')",
        ClientMessage = "This call must state the {type} it acts on in '{property}', and it states none.")]
    public static partial IGenericMessage TargetEmpty(ILogger<T> logger, string route, string type, string property, string referenceId);

    /// <summary>Logs a call refused because the token's <c>authorization_details</c> cannot be read.</summary>
    [MessageLogging(EventId = 101004, Level = LogLevel.Warning,
        Message = "Refused {route}: the token's authorization_details cannot be read ({reason}) (reference '{referenceId}')",
        ClientMessage = "Your token's authorization_details cannot be read ({reason}), so nothing it grants can be checked.")]
    public static partial IGenericMessage DetailsUnreadable(ILogger<T> logger, string route, string reason, string referenceId);

    /// <summary>Logs a call refused because the resolver of a target's kind failed.</summary>
    [MessageLogging(EventId = 101005, Level = LogLevel.Warning,
        Message = "Refused {route}: the '{kind}' kind could not resolve its target '{target}' of type '{type}' ({reason}) (reference '{referenceId}')",
        ClientMessage = "This call acts on {type} '{target}', which could not be resolved as a '{kind}' ({reason}), so nothing can show your token reaches it.")]
    public static partial IGenericMessage KindResolveFailed(ILogger<T> logger, string route, string kind, string type, string target, string reason, string referenceId);

    /// <summary>Logs a call refused because a target's kind resolved it to no values, so nothing can be shown reached.</summary>
    [MessageLogging(EventId = 101006, Level = LogLevel.Warning,
        Message = "Refused {route}: the '{kind}' kind resolved the target '{target}' of type '{type}' to no values (reference '{referenceId}')",
        ClientMessage = "This call acts on {type} '{target}', which resolved as a '{kind}' to nothing, so nothing can show your token reaches it.")]
    public static partial IGenericMessage KindResolvedNothing(ILogger<T> logger, string route, string kind, string type, string target, string referenceId);

    /// <summary>Logs a call refused because its credential is of no kind in <c>CredentialKinds</c>, so nothing states how to judge it (FDW-9787).</summary>
    [MessageLogging(EventId = 101007, Level = LogLevel.Warning,
        Message = "Refused {route}: its credential is of no known kind, its identities carry the authentication types '{authenticationTypes}' (reference '{referenceId}')",
        ClientMessage = "This call was refused because the kind of credential it came with is not known, so nothing states how to judge it.")]
    public static partial IGenericMessage CredentialKindUnknown(ILogger<T> logger, string route, string authenticationTypes, string referenceId);

    /// <summary>Logs a call refused because the details that reach its target state actions that cover none of the route's permissions (FDW-9788).</summary>
    [MessageLogging(EventId = 101008, Level = LogLevel.Warning,
        Message = "Refused {route}: the details of type '{type}' that reach '{target}' state no action that covers {permissions} (reference '{referenceId}')",
        ClientMessage = "This call needs {permissions} on {type} '{target}', which no authorization detail in your token that reaches it grants.")]
    public static partial IGenericMessage ActionNotPermitted(ILogger<T> logger, string route, string type, string target, string permissions, string referenceId);

    /// <summary>Logs a request declaring a target of a type that is not in <c>AuthorizationDetailTypes</c>; the host stops.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Critical,
        Message = "{request}.{property} declares an authorization target of type '{type}', which is not one of the declared authorization detail types ({known})")]
    public static partial IGenericMessage TypeUnknown(ILogger<T> logger, string request, string property, string type, string known);

    /// <summary>Logs a request class declaring a target whose property it does not set or does not have; the host stops.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Critical,
        Message = "{request} declares an authorization target of type '{type}' on the class, and '{property}' is not a public property of it; set Property to the property that holds the target")]
    public static partial IGenericMessage PropertyMissing(ILogger<T> logger, string request, string type, string property);

    /// <summary>Logs a request declaring a target on a property that cannot be read as targets; the host stops.</summary>
    [MessageLogging(EventId = 91003, Level = LogLevel.Critical,
        Message = "{request}.{property} declares an authorization target of type '{type}', and its type {propertyType} cannot be read as targets (text, a Guid, an int, a long, or a collection of them)")]
    public static partial IGenericMessage PropertyUnreadable(ILogger<T> logger, string request, string property, string type, string propertyType);

    /// <summary>Logs a request declaring a target of a kind that is not in <c>AuthorizationTargetKinds</c>; the host stops.</summary>
    [MessageLogging(EventId = 91004, Level = LogLevel.Critical,
        Message = "{request}.{property} declares an authorization target of kind '{kind}', which is not one of the declared authorization target kinds ({known})")]
    public static partial IGenericMessage KindUnknown(ILogger<T> logger, string request, string property, string kind, string known);
}
