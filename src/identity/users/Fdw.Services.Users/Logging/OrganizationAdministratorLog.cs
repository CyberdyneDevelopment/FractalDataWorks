using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Logging;

/// <summary>
/// MessageLogging for the starting roles and first administrator of a new organization (FDW-1758).
/// EventId ranges: 12735 (set), 21800 (no role named), 32735-32736 (the person has no account, the organization to copy is not found, 404), 72735-72736 (the roles or the
/// first administrator could not be set), 102735-102736 (not the tenant's own, 403).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("USERS")]
public static partial class OrganizationAdministratorLog<T>
{
    /// <summary>Logs that the first administrator of a new organization was set.</summary>
    [MessageLogging(EventId = 12735, Level = LogLevel.Information, Message = "User '{administratorId}' is the first administrator of the new organization '{organizationId}' of tenant '{tenantId}', holding role '{roleName}'")]
    public static partial IGenericMessage Set(ILogger<T> logger, Guid organizationId, Guid tenantId, Guid administratorId, string roleName);

    /// <summary>Logs that the named first administrator has no account.</summary>
    [MessageLogging(EventId = 32735, Level = LogLevel.Warning, Message = "An organization was not made: user '{administratorId}', named as its first administrator, has no account")]
    public static partial IGenericMessage AdministratorNotFound(ILogger<T> logger, Guid administratorId);

    /// <summary>Logs that the organization whose roles are to be copied does not exist.</summary>
    [MessageLogging(EventId = 32736, Level = LogLevel.Warning, Message = "An organization was not made: organization '{organizationId}', whose roles are to be copied, does not exist")]
    public static partial IGenericMessage TemplateNotFound(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs that the new organization's roles could not be copied; the organization is removed again.</summary>
    [MessageLogging(EventId = 72735, Level = LogLevel.Error, Message = "The roles of organization '{templateId}' could not be copied to the new organization '{organizationId}': {reason}; the organization is being removed again")]
    public static partial IGenericMessage RolesNotCopied(ILogger<T> logger, Guid templateId, Guid organizationId, string? reason);

    /// <summary>Logs that the first administrator could not be given the role in the new organization; the organization is removed again.</summary>
    [MessageLogging(EventId = 72736, Level = LogLevel.Error, Message = "User '{administratorId}' could not be given role '{roleName}' in the new organization '{organizationId}': {reason}; the organization is being removed again")]
    public static partial IGenericMessage RoleNotGiven(ILogger<T> logger, Guid administratorId, string roleName, Guid organizationId, string? reason);

    /// <summary>Logs that the person named as first administrator is not a member of the tenant.</summary>
    [MessageLogging(EventId = 102735, Level = LogLevel.Warning, Message = "An organization was not made: user '{administratorId}', named as its first administrator, is not a member of tenant '{tenantId}'")]
    public static partial IGenericMessage AdministratorNotInTenant(ILogger<T> logger, Guid administratorId, Guid tenantId);

    /// <summary>Logs that the organization whose roles are to be copied belongs to another tenant.</summary>
    [MessageLogging(EventId = 102736, Level = LogLevel.Warning, Message = "An organization was not made in tenant '{tenantId}': organization '{templateId}', whose roles are to be copied, belongs to another tenant")]
    public static partial IGenericMessage TemplateInOtherTenant(ILogger<T> logger, Guid tenantId, Guid templateId);

    /// <summary>Error: founding an organization needs the founder's role name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "Making an organization needs the name of the role its first administrator holds, and the name given is empty")]
    public static partial IGenericMessage FounderRoleNameRequired(ILogger<T> logger);
}
