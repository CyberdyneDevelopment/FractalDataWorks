using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Organizations.Logging;

/// <summary>Messages of making, changing and deleting an organization (FDW-9990).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ORGWRITER")]
public static partial class OrganizationWriterLog<T>
{
    /// <summary>Logs an organization that was made.</summary>
    [MessageLogging(EventId = 10001, Level = LogLevel.Information, Message = "Organization {organizationId} was made with the slug '{slug}' in tenant {tenantId}")]
    public static partial IGenericMessage OrganizationMade(ILogger<T> logger, Guid organizationId, string slug, Guid tenantId);

    /// <summary>Logs an organization that was changed.</summary>
    [MessageLogging(EventId = 10002, Level = LogLevel.Information, Message = "Organization {organizationId} was changed")]
    public static partial IGenericMessage OrganizationChanged(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs an organization that was deleted.</summary>
    [MessageLogging(EventId = 10003, Level = LogLevel.Information, Message = "Organization {organizationId} was deleted")]
    public static partial IGenericMessage OrganizationDeleted(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs an organization without a name.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "An organization requires a name", ClientMessage = "An organization requires a name")]
    public static partial IGenericMessage NameRequired(ILogger<T> logger);

    /// <summary>Logs an organization without a slug.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Warning, Message = "An organization requires a slug", ClientMessage = "An organization requires a slug")]
    public static partial IGenericMessage SlugRequired(ILogger<T> logger);

    /// <summary>Logs a name or a slug another organization of the tenant already has as its name or its slug.</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning, Message = "Another organization of tenant {tenantId} already has '{nameOrSlug}' as its name or its slug", ClientMessage = "Another organization already has '{nameOrSlug}' as its name or its slug")]
    public static partial IGenericMessage NameOrSlugTaken(ILogger<T> logger, string nameOrSlug, Guid tenantId);

    /// <summary>Logs a change a tenant's default organization does not allow: the tenant's people act in it until they choose another.</summary>
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "Organization {organizationId} is its tenant's default organization, which cannot be made inactive or deleted", ClientMessage = "The default organization cannot be made inactive or deleted")]
    public static partial IGenericMessage DefaultOrganizationProtected(ILogger<T> logger, Guid organizationId);

    /// <summary>Logs a second default organization that was refused.</summary>
    [MessageLogging(EventId = 41002, Level = LogLevel.Warning, Message = "Tenant {tenantId} already has a default organization, so the organization '{slug}' was not made", ClientMessage = "The tenant already has a default organization")]
    public static partial IGenericMessage DefaultOrganizationExists(ILogger<T> logger, Guid tenantId, string slug);

    /// <summary>Logs an organization of a type this host does not have.</summary>
    [MessageLogging(EventId = 20003, Level = LogLevel.Warning, Message = "No organization type has the name '{type}', so the organization was not made",
        ClientMessage = "No organization type has the name '{type}'")]
    public static partial IGenericMessage TypeNotFound(ILogger<T> logger, string type);
}
