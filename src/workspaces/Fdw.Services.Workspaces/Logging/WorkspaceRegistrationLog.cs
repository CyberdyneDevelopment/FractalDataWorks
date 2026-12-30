using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>Messages of the workspace service type's registration (FDW-4556).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceRegistrationLog<T>
{
    /// <summary>Logs that the workspace service type registered a service.</summary>
    [MessageLogging(EventId = 11705, Level = LogLevel.Trace, Message = "The workspace service type registered {serviceName}")]
    public static partial IGenericMessage Registered(ILogger<T> logger, string serviceName);

    /// <summary>Logs that the host registered the workspace service type but nothing registered the descriptions writer it writes each workspace's description with.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60343, Level = LogLevel.Critical,
        Message = "The workspace domain is registered but nothing registered IDescriptionWriter, which it writes each workspace's description with in the unit of the write; register the Descriptions service type (Fdw.Services.Descriptions, DescriptionServiceTypes); the host does not start",
        ClientMessage = "The workspace domain needs the Descriptions service type to be registered, and it is not")]
    public static partial IGenericMessage DescriptionWriterNotRegistered(ILogger<T> logger);

    /// <summary>Logs that the host registered the workspace service type but nothing registered the document record stores a workspace's documents are saved through (FDW-8981).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60395, Level = LogLevel.Critical,
        Message = "The workspace domain is registered but nothing registered IDocumentRecordStores, which it saves each workspace document's record through; register the Connections service type",
        ClientMessage = "The workspace domain needs the Connections service type to be registered, and it is not")]
    public static partial IGenericMessage DocumentRecordStoresNotRegistered(ILogger<T> logger);

    /// <summary>Logs that the host registered the workspace service type but nothing registered the file stores a workspace's documents are stored in (FDW-8981).</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60396, Level = LogLevel.Critical,
        Message = "The workspace domain is registered but nothing registered IDocumentStores, which it stores each workspace document's file in; register the Connections service type",
        ClientMessage = "The workspace domain needs the Connections service type to be registered, and it is not")]
    public static partial IGenericMessage DocumentStoresNotRegistered(ILogger<T> logger);

    /// <summary>Logs that the host registered the workspace service type but nothing registered the inherited settings, which say what item types a tenant's workspaces may hold.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60397, Level = LogLevel.Critical,
        Message = "The workspace domain is registered but nothing registered IInheritedSettings, which say what item types a tenant's workspaces may hold; register the Settings service type",
        ClientMessage = "The workspace domain needs the Settings service type to be registered, and it is not")]
    public static partial IGenericMessage InheritedSettingsNotRegistered(ILogger<T> logger);
}
