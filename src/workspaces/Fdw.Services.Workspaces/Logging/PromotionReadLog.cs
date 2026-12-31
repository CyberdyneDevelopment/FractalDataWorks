using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>
/// MessageLogging for <see cref="IPromotionSources"/> and the reads that ask it where a promoted thing came from (FDW-8984).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class PromotionReadLog<T>
{
    /// <summary>Logs that the workspaces one thing was promoted out of are being read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="workspaceName">The workspace the thing is in.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11820, Level = LogLevel.Trace,
        Message = "Reading the workspaces {resourceType} '{resourceId}' was promoted out of, from workspace '{workspaceName}'")]
    public static partial IGenericMessage ReadingHops(ILogger<T> logger, string resourceType, string resourceId, string workspaceName);

    /// <summary>Logs how many moves of one thing were found.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="count">How many hops lead to the workspace.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11821, Level = LogLevel.Debug,
        Message = "{resourceType} '{resourceId}' reached the workspace through {count} promotion(s)")]
    public static partial IGenericMessage HopsRead(ILogger<T> logger, string resourceType, string resourceId, int count);

    /// <summary>Logs that a source workspace is left out of a read because the caller may not view it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="sourceName">The workspace left out.</param>
    /// <param name="subject">What the read was about, as a phrase.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    /// <remarks>Why Information: this is the designed answer for a reader without standing, and the only record that the workspace was left out; the caller is told nothing of it.</remarks>
    [MessageLogging(EventId = 11822, Level = LogLevel.Information,
        Message = "Workspace '{sourceName}' is left out of the read about {subject}: the caller may not view it")]
    public static partial IGenericMessage SourceLeftOut(ILogger<T> logger, string sourceName, string subject);

    /// <summary>Logs that a thing was never promoted, so there is nothing to say of where it came from.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="resourceType">The thing's kind.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11823, Level = LogLevel.Debug,
        Message = "{resourceType} '{resourceId}' was never promoted, so it has no promoted-from")]
    public static partial IGenericMessage NeverPromoted(ILogger<T> logger, string resourceType, string resourceId);

    /// <summary>Logs how many notes a read about one subject answered with.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="subjectKind">The subject's kind.</param>
    /// <param name="subjectId">The subject's Id.</param>
    /// <param name="count">How many notes.</param>
    /// <param name="workspaceCount">How many workspaces they were read from.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11824, Level = LogLevel.Debug,
        Message = "{count} note(s) about {subjectKind} '{subjectId}' read from {workspaceCount} workspace(s)")]
    public static partial IGenericMessage DiscussionRead(ILogger<T> logger, string subjectKind, string subjectId, int count, int workspaceCount);
}
