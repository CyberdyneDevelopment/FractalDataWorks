using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tenants.Logging;

/// <summary>Messages of making, changing, deleting and restoring a tenant (FDW-9987).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TENANTWRITER")]
public static partial class TenantWriterLog<T>
{
    /// <summary>Logs a tenant that was made.</summary>
    [MessageLogging(EventId = 10001, Level = LogLevel.Information, Message = "Tenant {tenantId} was made with the slug '{slug}' as {implementation}")]
    public static partial IGenericMessage TenantMade(ILogger<T> logger, Guid tenantId, string slug, string implementation);

    /// <summary>Logs a tenant that was changed.</summary>
    [MessageLogging(EventId = 10002, Level = LogLevel.Information, Message = "Tenant {tenantId} was changed")]
    public static partial IGenericMessage TenantChanged(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs a tenant that was deleted.</summary>
    [MessageLogging(EventId = 10003, Level = LogLevel.Information, Message = "Tenant {tenantId} was deleted")]
    public static partial IGenericMessage TenantDeleted(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs a tenant that was restored.</summary>
    [MessageLogging(EventId = 10004, Level = LogLevel.Information, Message = "Tenant {tenantId} was restored")]
    public static partial IGenericMessage TenantRestored(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs a tenant without a name.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "A tenant requires a name", ClientMessage = "A tenant requires a name")]
    public static partial IGenericMessage NameRequired(ILogger<T> logger);

    /// <summary>Logs a tenant without a slug.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Warning, Message = "A tenant requires a slug", ClientMessage = "A tenant requires a slug")]
    public static partial IGenericMessage SlugRequired(ILogger<T> logger);

    /// <summary>Logs a new tenant whose implementation is none this host has.</summary>
    [MessageLogging(EventId = 20003, Level = LogLevel.Warning, Message = "No tenant implementation has the name '{implementation}', so the tenant was not made", ClientMessage = "'{implementation}' is not a kind of tenant")]
    public static partial IGenericMessage ImplementationNotFound(ILogger<T> logger, string implementation);

    /// <summary>Logs that no global tenant exists to take a new tenant's colors from.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Error, Message = "The tenant was not made: there is no global tenant to take its colors from")]
    public static partial IGenericMessage GlobalTenantNotFound(ILogger<T> logger);

    /// <summary>Logs a name or a slug another tenant already has as its name or its slug.</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning, Message = "Another tenant already has '{nameOrSlug}' as its name or its slug", ClientMessage = "Another tenant already has '{nameOrSlug}' as its name or its slug")]
    public static partial IGenericMessage NameOrSlugTaken(ILogger<T> logger, string nameOrSlug);

    /// <summary>Logs a change the global tenant does not allow: the platform itself runs in it.</summary>
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "Tenant {tenantId} is the global tenant, which cannot be made inactive or deleted", ClientMessage = "The global tenant cannot be made inactive or deleted")]
    public static partial IGenericMessage GlobalTenantProtected(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs a delete of a tenant that is never deleted: the global tenant and the system tenants (FDW-9989).</summary>
    [MessageLogging(EventId = 41005, Level = LogLevel.Warning, Message = "Tenant {tenantId} is a {implementation} tenant, which cannot be deleted", ClientMessage = "The global and the system tenants cannot be deleted")]
    public static partial IGenericMessage PermanentTenantProtected(ILogger<T> logger, Guid tenantId, string implementation);

    /// <summary>Logs a second global tenant that was refused.</summary>
    [MessageLogging(EventId = 41002, Level = LogLevel.Warning, Message = "A global tenant already exists and there is only one, so the tenant '{slug}' was not made", ClientMessage = "There is already a global tenant")]
    public static partial IGenericMessage GlobalTenantExists(ILogger<T> logger, string slug);

    /// <summary>Logs a delete of a tenant that is still active.</summary>
    [MessageLogging(EventId = 41004, Level = LogLevel.Warning, Message = "Tenant {tenantId} is still active; only an inactive tenant can be deleted", ClientMessage = "Make the tenant inactive before you delete it")]
    public static partial IGenericMessage TenantStillActive(ILogger<T> logger, Guid tenantId);

    /// <summary>Refuses a tenant whose request names no slug for its default organization; there is no default (FDW-3838).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="slug">The tenant's slug.</param>
    /// <returns>The structured message.</returns>
    [MessageLogging(EventId = 20004, Level = LogLevel.Warning, Message = "The tenant '{slug}' was not made: the request names no slug for its organization", ClientMessage = "A tenant requires a slug for its organization")]
    public static partial IGenericMessage OrganizationSlugRequired(ILogger<T> logger, string slug);
}
