using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>MessageLogging for the gate a release of an owned item passes (FDW-8121): the code is the number.</summary>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceOwnedItemGateLog
{
    /// <summary>Refuses a change that touches owned items when no package registered the decision of it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="count">How many owned items the change touches.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91763, Level = LogLevel.Error,
        Message = "A change of workspace '{workspaceName}' touches {count} owned item(s), and this host registered no decision of who may make it",
        ClientMessage = "The change to workspace '{workspaceName}' was not made: who may make a change that touches what it owns cannot be decided here.")]
    public static partial IGenericMessage NoDecisionRegistered(ILogger logger, string workspaceName, int count);

    /// <summary>Refuses a release of an owned row whose kind this host does not know.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="kind">The kind the row states.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91764, Level = LogLevel.Error,
        Message = "Workspace '{workspaceName}' owns a '{kind}', no such resource kind is registered on this host, and whether its release is decided cannot be told",
        ClientMessage = "The change to workspace '{workspaceName}' was not made: it owns a '{kind}', which this host does not know.")]
    public static partial IGenericMessage KindUnknown(ILogger logger, string workspaceName, string kind);
}
