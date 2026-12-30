using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>MessageLogging for a promotion of items between workspaces (FDW-8982).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspacePromotionLog<T>
{
    /// <summary>Records that a set is being judged before anything is written.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="sourceName">The workspace the items leave.</param>
    /// <param name="targetName">The workspace they move into.</param>
    /// <param name="count">How many items are asked for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11800, Level = LogLevel.Trace,
        Message = "Judging the promotion of {count} item(s) from workspace '{sourceName}' to workspace '{targetName}'")]
    public static partial IGenericMessage Judging(ILogger<T> logger, string sourceName, string targetName, int count);

    /// <summary>Records that a set was refused and nothing was written.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="sourceName">The workspace the items leave.</param>
    /// <param name="targetName">The workspace they move into.</param>
    /// <param name="count">How many refusals were found.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11801, Level = LogLevel.Information,
        Message = "The promotion from workspace '{sourceName}' to workspace '{targetName}' was refused for {count} reason(s); nothing was moved")]
    public static partial IGenericMessage Refused(ILogger<T> logger, string sourceName, string targetName, int count);

    /// <summary>Records that one item's owning row is retired and its mover is asked to write.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The item's kind.</param>
    /// <param name="label">The item's name.</param>
    /// <param name="targetName">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11802, Level = LogLevel.Debug,
        Message = "Moving the {kind} '{label}' into workspace '{targetName}'")]
    public static partial IGenericMessage Moving(ILogger<T> logger, string kind, string label, string targetName);

    /// <summary>Records that a set was moved and committed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="sourceName">The workspace the items left.</param>
    /// <param name="targetName">The workspace they moved into.</param>
    /// <param name="count">How many items moved.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11803, Level = LogLevel.Information,
        Message = "Promoted {count} item(s) from workspace '{sourceName}' to workspace '{targetName}'")]
    public static partial IGenericMessage Promoted(ILogger<T> logger, string sourceName, string targetName, int count);

    /// <summary>Records the promotions a workspace was read with.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="arrived">How many items arrived in it.</param>
    /// <param name="left">How many left it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11804, Level = LogLevel.Trace,
        Message = "Read the promotions of workspace '{workspaceName}': {arrived} arrived, {left} left")]
    public static partial IGenericMessage Listed(ILogger<T> logger, string workspaceName, int arrived, int left);

    /// <summary>Records that the promotions of a workspace could not be read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="reason">The reason the read failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91800, Level = LogLevel.Error,
        Message = "The promotions of workspace '{workspaceName}' could not be read: {reason}",
        ClientMessage = "The promotions of workspace '{workspaceName}' could not be read.")]
    public static partial IGenericMessage NotRead(ILogger<T> logger, string workspaceName, string reason);

    /// <summary>Records that the path the promotion rows live in was not declared.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataStore">The configuration connection.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91801, Level = LogLevel.Error,
        Message = "The promotion records of connection '{dataStore}' cannot be read: the host declares no path for them",
        ClientMessage = "The promotions could not be read: the host does not say where they are kept.")]
    public static partial IGenericMessage PathNotDeclared(ILogger<T> logger, string dataStore);
}
