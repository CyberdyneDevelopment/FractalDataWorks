using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tenants.Logging;

/// <summary>
/// Messages of reading a tenant and a person's membership from the configuration store (FDW-6528, FDW-9987). Each reason a lookup
/// fails is its own message, so a run's refusal says whether the person is not a member or the read failed.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TENANTLOOKUP")]
public static partial class TenantLookupLog<T>
{
    /// <summary>Logs that no tenant has the Id.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Tenant {tenantId} does not exist, or is not visible to the caller", ClientMessage = "The tenant was not found")]
    public static partial IGenericMessage TenantNotFound(ILogger<T> logger, Guid tenantId);

    /// <summary>Logs that no tenant has the name or the slug.</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "No tenant has the name or the slug '{nameOrSlug}', or it is not visible to the caller", ClientMessage = "The tenant was not found")]
    public static partial IGenericMessage TenantNameOrSlugNotFound(ILogger<T> logger, string nameOrSlug);

    /// <summary>Logs that the person given to a tenant access question is not an Id.</summary>
    [MessageLogging(EventId = 30003, Level = LogLevel.Warning, Message = "The person '{userId}' is not an Id, so whether they may act in a tenant cannot be asked", ClientMessage = "The person is not valid")]
    public static partial IGenericMessage UserIdNotAnId(ILogger<T> logger, string userId);

    /// <summary>Logs that the configuration store could not be reached to read a tenant or a membership.</summary>
    [MessageLogging(EventId = 60001, Level = LogLevel.Error, Message = "The tenants could not be read: the configuration store is not available: {reason}")]
    public static partial IGenericMessage StoreUnavailable(ILogger<T> logger, string reason);

    /// <summary>Logs a question about organization access on a host that has no organization access provider.</summary>
    [MessageLogging(EventId = 60002, Level = LogLevel.Error, Message = "This host has no organization access provider, so it does not answer '{operation}'")]
    public static partial IGenericMessage OperationNotAnswered(ILogger<T> logger, string operation);

    /// <summary>Logs a tenant whose implementation is none this host has. It is never taken for another: the implementation says whether the tenant is the home tenant.</summary>
    [MessageLogging(EventId = 60004, Level = LogLevel.Error, Message = "Tenant {tenantId} has the implementation '{implementation}', which this host does not have, so the tenant is not answered")]
    public static partial IGenericMessage ImplementationUnknown(ILogger<T> logger, Guid tenantId, string implementation);

    /// <summary>Logs a container the single-tenant option reads that the host's schema does not declare, so the host does not start.</summary>
    [MessageLogging(EventId = 60003, Level = LogLevel.Critical, Message = "This host runs the SingleTenant multitenancy option, which reads tenants from container '{container}' of path '{path}' on data store '{dataStore}', and its configurationSchema.json does not declare it, so the host does not start")]
    public static partial IGenericMessage ContainerNotDeclared(ILogger<T> logger, string dataStore, string path, string container);

    /// <summary>Logs that reading the tenants failed.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "The tenants could not be read: {reason}")]
    public static partial IGenericMessage ReadFailed(ILogger<T> logger, string reason);

    /// <summary>Logs that reading the features or the roles of tenants failed.</summary>
    [MessageLogging(EventId = 90003, Level = LogLevel.Error, Message = "The rows of '{container}' could not be read, so the tenants are not answered: {reason}")]
    public static partial IGenericMessage TenantDetailReadFailed(ILogger<T> logger, string container, string reason);

    /// <summary>Logs that reading a person's memberships failed.</summary>
    [MessageLogging(EventId = 90002, Level = LogLevel.Error, Message = "The memberships of person '{userId}' could not be read: {reason}")]
    public static partial IGenericMessage MembershipReadFailed(ILogger<T> logger, string userId, string reason);
}
