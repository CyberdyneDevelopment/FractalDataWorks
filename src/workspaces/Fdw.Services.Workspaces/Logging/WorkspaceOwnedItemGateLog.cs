using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>MessageLogging for the gate a release of an owned item passes (FDW-8121): the code is the number.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceOwnedItemGateLog<T>
{
    /// <summary>Refuses a change that touches owned items when no package registered the decision of it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="count">How many owned items the change touches.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91763, Level = LogLevel.Error,
        Message = "A change of workspace '{workspaceName}' touches {count} owned item(s), and this host registered no decision of who may make it",
        ClientMessage = "The change to workspace '{workspaceName}' was not made: who may make a change that touches what it owns cannot be decided here.")]
    public static partial IGenericMessage NoDecisionRegistered(ILogger<T> logger, string workspaceName, int count);
}
