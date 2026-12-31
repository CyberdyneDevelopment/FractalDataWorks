using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Source-generated logging methods for the check of a data set's owner (FDW-8785).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetOwnerLog<T>
{
    /// <summary>Traces that the owner a write states is being checked.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="kind">The stated owner's kind.</param>
    /// <param name="ownerId">The stated owner's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31771, Level = LogLevel.Debug,
        Message = "Checking the owner {kind} {ownerId} stated for data set '{name}'")]
    public static partial IGenericMessage Checking(ILogger<T> logger, string name, string kind, Guid ownerId);

    /// <summary>Traces that the owner a write states is the one the data set already has, so it is not judged again.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="kind">The owner's kind.</param>
    /// <param name="ownerId">The owner's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31772, Level = LogLevel.Debug,
        Message = "The owner {kind} {ownerId} stated for data set '{name}' is the one it has: it is not checked again")]
    public static partial IGenericMessage Unchanged(ILogger<T> logger, string name, string kind, Guid ownerId);

    /// <summary>The workspace that owns the data set is one the caller may not view, so the refusal does not name it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101771, Level = LogLevel.Warning,
        Message = "Data set '{name}' may not be given another owner: the caller may not manage the data sets of the workspace that owns it, and may not view that workspace",
        ClientMessage = "Giving {name} another owner requires the right to manage data sets in the workspace that owns it.")]
    public static partial IGenericMessage PresentWorkspaceHidden(ILogger<T> logger, string name);

    /// <summary>The workspace that owns the data set is not there, and the caller does not hold the permission that gives its data sets away.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="permission">The permission the caller does not hold.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 101772, Level = LogLevel.Warning,
        Message = "Data set '{name}' may not be given another owner: the workspace that owns it no longer exists and the caller does not hold '{permission}'",
        ClientMessage = "Giving {name} another owner requires {permission}, because the workspace that owns it no longer exists.")]
    public static partial IGenericMessage PresentWorkspaceGone(ILogger<T> logger, string name, string permission);
}
