using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Logging;

/// <summary>
/// MessageLogging for setting the first administrator of a new tenant (FDW-1578).
/// EventId ranges: 12730 (set), 21801 (no role named), 32730 (the person has no account, 404), 72730-72731 (the membership or the role could not be set).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("USERS")]
public static partial class TenantAdministratorLog<T>
{
    [MessageLogging(EventId = 12730, Level = LogLevel.Information, Message = "User '{administratorId}' is the first administrator of the new tenant '{tenantId}', holding role '{roleName}'")]
    public static partial IGenericMessage Set(ILogger<T> logger, Guid tenantId, Guid administratorId, string roleName);

    /// <summary>Logs that the named first administrator has no account.</summary>
    [MessageLogging(EventId = 32730, Level = LogLevel.Warning, Message = "A tenant was not made: user '{administratorId}', named as its first administrator, has no account")]
    public static partial IGenericMessage AdministratorNotFound(ILogger<T> logger, Guid administratorId);

    /// <summary>Logs that the first administrator could not be made a member of the new tenant.</summary>
    [MessageLogging(EventId = 72730, Level = LogLevel.Error, Message = "User '{administratorId}' could not be made a member of the new tenant '{tenantId}': {reason}; the tenant is being removed again")]
    public static partial IGenericMessage MembershipNotSaved(ILogger<T> logger, Guid administratorId, Guid tenantId, string? reason);

    /// <summary>Logs that the first administrator could not be given the role in the new tenant.</summary>
    [MessageLogging(EventId = 72731, Level = LogLevel.Error, Message = "User '{administratorId}' could not be given role '{roleName}' in the new tenant '{tenantId}': {reason}; the tenant is being removed again")]
    public static partial IGenericMessage RoleNotGiven(ILogger<T> logger, Guid administratorId, string roleName, Guid tenantId, string? reason);

    /// <summary>Error: founding a tenant needs the administrator's role name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Making a tenant needs the name of the role its administrator holds, and the name given is empty")]
    public static partial IGenericMessage FounderRoleNameRequired(ILogger<T> logger);
}
