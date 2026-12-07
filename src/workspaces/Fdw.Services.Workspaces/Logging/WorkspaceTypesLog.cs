using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>MessageLogging for the workspace types and the collection that holds them (FDW-9443).</summary>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceTypesLog
{
    /// <summary>Logs that a workspace type is registering its provider.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The type's name.</param>
    /// <param name="container">The table its rows live in.</param>
    /// <param name="holdsDevelopmentWork">Whether a workspace of the type holds development work.</param>
    /// <param name="acceptsPromotions">Whether a workspace of the type accepts promotions.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11870, Level = LogLevel.Debug,
        Message = "Registering workspace type {typeName}: rows in {container}, holds development work {holdsDevelopmentWork}, accepts promotions {acceptsPromotions}")]
    public static partial IGenericMessage TypeRegistering(ILogger logger, string typeName, string container, bool holdsDevelopmentWork, bool acceptsPromotions);

    /// <summary>Logs that a workspace type registered the provider of its table.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The type's name.</param>
    /// <param name="providerName">The provider registered.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11871, Level = LogLevel.Trace, Message = "The workspace type {typeName} registered {providerName}")]
    public static partial IGenericMessage ProviderRegistered(ILogger logger, string typeName, string providerName);

    /// <summary>Logs that a workspace type was attached to the workspace domain provider under its name.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The type's name.</param>
    /// <param name="container">The table its rows live in.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11872, Level = LogLevel.Information, Message = "Attached workspace type {typeName} to the workspace domain provider; its rows are read from {container}")]
    public static partial IGenericMessage TypeAttached(ILogger logger, string typeName, string container);

    /// <summary>Logs that the workspace domain provider was registered by the workspace types collection.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeCount">How many workspace types the collection holds.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11873, Level = LogLevel.Information, Message = "Registered the workspace domain provider; {typeCount} workspace types are attached to it as the host starts")]
    public static partial IGenericMessage DomainProviderRegistered(ILogger logger, int typeCount);

    /// <summary>Logs that a workspace type could not be attached because no workspace domain provider is registered.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="typeName">The type's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61870, Level = LogLevel.Critical,
        Message = "The workspace type {typeName} cannot be attached: nothing registered IWorkspaceConfigurationProvider, the workspace domain provider the WorkspaceTypes collection registers; the host does not start",
        ClientMessage = "A workspace type cannot be attached because the workspace domain is not registered")]
    public static partial IGenericMessage DomainProviderMissing(ILogger logger, string typeName);
}
