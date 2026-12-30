using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization.Logging;

/// <summary>
/// MessageLogging for giving a new organization its starting roles and first administrator (FDW-1758).
/// EventId ranges: 12760-12762 (done), 22760-22761 (the organization to copy has no roles, 400).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHORIZATION")]
public static partial class OrganizationBootstrapLog<T>
{
    /// <summary>Logs that an organization was given a copy of the roles of another.</summary>
    [MessageLogging(EventId = 12760, Level = LogLevel.Information, Message = "Organization '{toOrganizationId}' was given {count} roles copied from organization '{fromOrganizationId}'")]
    public static partial IGenericMessage RolesCopied(ILogger<T> logger, Guid fromOrganizationId, Guid toOrganizationId, int count);

    /// <summary>Logs that the roles and members of an organization were removed again.</summary>
    [MessageLogging(EventId = 12761, Level = LogLevel.Information, Message = "The roles and members of organization '{organizationId}' were removed again")]
    public static partial IGenericMessage Cleared(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs that the default organization of a new tenant was given its starting roles.</summary>
    [MessageLogging(EventId = 12762, Level = LogLevel.Information, Message = "The default organization '{organizationId}' of the new tenant '{tenantId}' was given {count} starting roles")]
    public static partial IGenericMessage StartingRolesGiven(ILogger<T> logger, Guid organizationId, Guid tenantId, int count);

    /// <summary>Logs that the organization to copy the roles from has none.</summary>
    [MessageLogging(EventId = 22760, Level = LogLevel.Warning,
        Message = "Organization '{organizationId}' has no roles to copy",
        ClientMessage = "The organization to copy the roles from has none. Add a role to it first")]
    public static partial IGenericMessage NothingToCopy(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs that a tenant was refused because the global tenant has no roles for it to start with.</summary>
    [MessageLogging(EventId = 22761, Level = LogLevel.Error,
        Message = "A tenant was not made: organization '{organizationId}', the default one of the global tenant, has no roles for a new tenant to start with",
        ClientMessage = "A new tenant starts with the roles of the global tenant's default organization, and it has none. Add a role to it first")]
    public static partial IGenericMessage NoStartingRoles(ILogger<T> logger, Guid organizationId);
}
