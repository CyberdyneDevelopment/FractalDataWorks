using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>Messages of the decision whether a connection may belong to an organization (FDW-10001).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionOwnerLog<T>
{
    /// <summary>Logs that a caller may give a connection to an organization, or to its tenant as a whole.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection.</param>
    /// <param name="organizationId">The organization; null for the tenant as a whole.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 12830, Level = LogLevel.Debug, Message = "Connection '{connectionName}' may belong to organization {organizationId}")]
    public static partial IGenericMessage OwnerAdmitted(ILogger<T> logger, string connectionName, Guid? organizationId);

    /// <summary>Logs that a connection is given to an organization of a tenant other than the connection's own.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="organizationTenantId">The organization's tenant.</param>
    /// <param name="connectionTenantId">The connection's tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 22830, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' cannot belong to organization {organizationId}: that is an organization of tenant {organizationTenantId}, and the connection is in tenant {connectionTenantId}",
        ClientMessage = "A connection can only belong to an organization of its own tenant")]
    public static partial IGenericMessage OrganizationOfAnotherTenant(
        ILogger<T> logger, string connectionName, Guid organizationId, Guid organizationTenantId, Guid connectionTenantId);

    /// <summary>Logs that a connection is given to an organization that is not active.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection.</param>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 22831, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' cannot belong to organization {organizationId}: the organization is not active",
        ClientMessage = "A connection cannot belong to an organization that is not active")]
    public static partial IGenericMessage OrganizationNotActive(ILogger<T> logger, string connectionName, Guid organizationId);

    /// <summary>Logs that a connection is given to an organization that is not there, or that the caller cannot see.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection.</param>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 32830, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' cannot belong to organization {organizationId}: it does not exist, or is not visible to the caller",
        ClientMessage = "The organization was not found")]
    public static partial IGenericMessage OrganizationNotFound(ILogger<T> logger, string connectionName, Guid organizationId);
}
