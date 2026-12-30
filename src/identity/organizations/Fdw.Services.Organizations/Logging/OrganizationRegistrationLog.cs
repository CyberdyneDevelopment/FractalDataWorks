using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Organizations.Logging;

/// <summary>Messages of registering the organization domain and its types.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ORGTYPES")]
public static partial class OrganizationRegistrationLog<T>
{
    /// <summary>Logs that the organization domain is registered.</summary>
    [MessageLogging(EventId = 10001, Level = LogLevel.Information, Message = "The organization domain is registered with {typeCount} types")]
    public static partial IGenericMessage DomainRegistered(ILogger<T> logger, int typeCount);

    /// <summary>Logs that a organization type was attached to the domain.</summary>
    [MessageLogging(EventId = 10002, Level = LogLevel.Information, Message = "Attached the organization type {typeName}; its rows are read from {container}")]
    public static partial IGenericMessage TypeAttached(ILogger<T> logger, string typeName, string container);

    /// <summary>Logs that nothing says where the organizations are stored, so the host does not start.</summary>
    [MessageLogging(EventId = 60001, Level = LogLevel.Critical, Message = "No OrganizationStore is registered, so nothing says where the organizations are stored; the host's multitenancy option registers it")]
    public static partial IGenericMessage StoreNotRegistered(ILogger<T> logger);
}
