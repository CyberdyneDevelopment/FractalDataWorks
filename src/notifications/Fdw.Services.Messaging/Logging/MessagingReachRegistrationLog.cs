using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Messaging.Logging;

/// <summary>Messages of the registration of the messaging services, which ask which tenants' rows a caller reaches (FDW-8429).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MESSAGING")]
public static partial class MessagingReachRegistrationLog<T>
{
    /// <summary>Logs that the host registered the default messaging service type but nothing registered the service that says which tenants' rows a caller reaches.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61001, Level = LogLevel.Critical,
        Message = "The default messaging service type is registered but nothing registered IExecutionTenantScopes, which says which tenants' UI comments a caller reaches; register the Operations service type (Fdw.Operations, OperationsServiceTypes); the host does not start",
        ClientMessage = "The messaging domain needs the Operations service type to be registered, and it is not")]
    public static partial IGenericMessage ExecutionTenantScopesNotRegistered(ILogger<T> logger);
}
