using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Multitenancy.Logging;

/// <summary>MessageLogging for the reading of a tenant's or an organization's people.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TENANTMEMBERS")]
internal static partial class TenantMembersLog<T>
{
    /// <summary>Logs that a stored row of a tenant or organization names no user.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "A row of '{containerName}' for '{ownerId}' names no user, so who has access cannot be read")]
    public static partial IGenericMessage RowNamesNoUser(ILogger<T> logger, string containerName, Guid ownerId);

    /// <summary>Logs that the host registers no store of organization access rows.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error,
        Message = "No organization access store is registered, so who has access to organization '{organizationId}' cannot be read")]
    public static partial IGenericMessage OrganizationAccessNotRegistered(ILogger<T> logger, Guid organizationId);
}
