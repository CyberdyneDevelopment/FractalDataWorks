using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tenants.Logging;

/// <summary>Messages of registering the tenant domain and its types.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TENANTTYPES")]
public static partial class TenantRegistrationLog<T>
{
    /// <summary>Logs that the tenant domain is registered.</summary>
    [MessageLogging(EventId = 10001, Level = LogLevel.Information, Message = "The tenant domain is registered with {typeCount} types")]
    public static partial IGenericMessage DomainRegistered(ILogger<T> logger, int typeCount);

    /// <summary>Logs that a tenant type was attached to the domain.</summary>
    [MessageLogging(EventId = 10002, Level = LogLevel.Information, Message = "Attached the tenant type {typeName}; its rows are read from {container}")]
    public static partial IGenericMessage TypeAttached(ILogger<T> logger, string typeName, string container);

    /// <summary>Logs that nothing says where the tenants are stored, so the host does not start.</summary>
    [MessageLogging(EventId = 60001, Level = LogLevel.Critical, Message = "No TenantStore is registered, so nothing says where the tenants are stored; the host's multitenancy option registers it")]
    public static partial IGenericMessage StoreNotRegistered(ILogger<T> logger);
}
