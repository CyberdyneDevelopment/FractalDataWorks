using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Logging;

/// <summary>
/// MessageLogging for making a tenant with its first administrator (FDW-1578).
/// EventId ranges: 10010 (Cancelled: the request was dropped before anything was made), 12730 (made), 32730 (the person has no account, 404), 72730-72734 (the membership or the role could not be set, the tenant left half-founded, the
/// tenant could not be removed again, its default organization or workspace could not be made).
/// </summary>
[MessageLoggingTypeCode("USERS")]
public static partial class TenantFoundingLog
{
    /// <summary>Logs that the default organization of a new tenant, or its default workspace, could not be made (FDW-3668).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="tenantId">The new tenant.</param>
    /// <param name="what">Which of the two could not be made.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 72733, Level = LogLevel.Error, Message = "The {what} of the new tenant '{tenantId}' could not be made: {reason}; the tenant is being removed again")]
    public static partial IGenericMessage DefaultsNotMade(ILogger logger, Guid tenantId, string what, string? reason);

    /// <summary>Logs that a tenant was made with its first administrator.</summary>
    [MessageLogging(EventId = 22736, Level = LogLevel.Warning, Message = "A tenant '{tenantSlug}' was not made: the founder named no slug for its first organization")]
    public static partial IGenericMessage OrganizationNotStated(ILogger logger, string tenantSlug);

    [MessageLogging(EventId = 12730, Level = LogLevel.Information, Message = "Tenant '{tenantId}' was made with user '{administratorId}' as its first administrator, holding role '{roleName}'")]
    public static partial IGenericMessage Founded(ILogger logger, Guid tenantId, Guid administratorId, string roleName);

    /// <summary>Logs that the named first administrator has no account.</summary>
    [MessageLogging(EventId = 32730, Level = LogLevel.Warning, Message = "A tenant was not made: user '{administratorId}', named as its first administrator, has no account")]
    public static partial IGenericMessage AdministratorNotFound(ILogger logger, Guid administratorId);

    /// <summary>Logs that the first administrator could not be made a member of the new tenant.</summary>
    [MessageLogging(EventId = 72730, Level = LogLevel.Error, Message = "User '{administratorId}' could not be made a member of the new tenant '{tenantId}': {reason}; the tenant is being removed again")]
    public static partial IGenericMessage MembershipNotSaved(ILogger logger, Guid administratorId, Guid tenantId, string? reason);

    /// <summary>Logs that the first administrator could not be given the role in the new tenant.</summary>
    [MessageLogging(EventId = 72731, Level = LogLevel.Error, Message = "User '{administratorId}' could not be given role '{roleName}' in the new tenant '{tenantId}': {reason}; the tenant is being removed again")]
    public static partial IGenericMessage RoleNotGiven(ILogger logger, Guid administratorId, string roleName, Guid tenantId, string? reason);

    /// <summary>Logs that what was made could not be removed again, so it must be removed by hand.</summary>
    [MessageLogging(EventId = 72732, Level = LogLevel.Critical, Message = "Tenant '{tenantId}' could not be removed again after its first administrator could not be set; remove the {what} by hand: {reason}")]
    public static partial IGenericMessage NotUndone(ILogger logger, Guid tenantId, string what, string? reason);

    /// <summary>Logs a founding whose request was dropped before its first write, so nothing was made (FDW-5271). The catalog's Cancelled number, 10010, Warning.</summary>
    [MessageLogging(EventId = 10010, Level = LogLevel.Warning, Message = "Tenant '{tenantSlug}' was not made: the request was cancelled before anything was written")]
    public static partial IGenericMessage FoundingNotStarted(ILogger logger, string tenantSlug);

    /// <summary>Logs a founding that failed and could not be undone whole: the tenant is left half-founded, and a repeat of the request answers 409 (FDW-5271).</summary>
    [MessageLogging(EventId = 72734, Level = LogLevel.Critical,
        Message = "Tenant '{tenantId}' was left half-founded: a step failed and what was made could not all be removed again: {reason}; a repeat of the request will be refused as a duplicate",
        ClientMessage = "The tenant was made but could not be finished or removed again, so sending the request again will be refused. Remove the tenant, or give its first administrator the role, by hand")]
    public static partial IGenericMessage LeftHalfFounded(ILogger logger, Guid tenantId, string reason);

    /// <summary>Error: founding a tenant needs the administrator's role name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Founding a tenant needs the name of the role its administrator holds, and the name given is empty")]
    public static partial IGenericMessage FounderRoleNameRequired(ILogger logger);
}
