using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Source-generated logging methods for the movers a promotion asks of data sets and data stores (FDW-8982).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class WorkspacePromotionMoverLog<T>
{
    /// <summary>Traces that a data set's move is being prepared.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataSetId">The data set's id.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31780, Level = LogLevel.Debug,
        Message = "Preparing the promotion of data set {dataSetId} into workspace '{target}'")]
    public static partial IGenericMessage PreparingDataSet(ILogger<T> logger, Guid dataSetId, string target);

    /// <summary>Traces that a data set's owner is written as the target workspace, in the unit of the promotion.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31781, Level = LogLevel.Information,
        Message = "Moving data set '{name}' into workspace '{target}'")]
    public static partial IGenericMessage MovingDataSet(ILogger<T> logger, string name, string target);

    /// <summary>Traces that a data store's move is being prepared.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataStoreId">The data store's id.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31782, Level = LogLevel.Debug,
        Message = "Preparing the promotion of data store {dataStoreId} into workspace '{target}'")]
    public static partial IGenericMessage PreparingDataStore(ILogger<T> logger, Guid dataStoreId, string target);

    /// <summary>Traces that a data store is made owned by the target workspace, in the unit of the promotion.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data store's name.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31783, Level = LogLevel.Information,
        Message = "Moving data store '{name}' into workspace '{target}'")]
    public static partial IGenericMessage MovingDataStore(ILogger<T> logger, string name, string target);

    /// <summary>Reports that an item a promotion asks to move is not there to be read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The item's kind.</param>
    /// <param name="id">The item's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31784, Level = LogLevel.Error,
        Message = "The {kind} {id} that a promotion asks to move is not there to be read: the workspace holds an owning row for it and nothing else holds the item",
        ClientMessage = "The {kind} {id} cannot be read, so it cannot be promoted")]
    public static partial IGenericMessage ItemNotRead(ILogger<T> logger, string kind, Guid id);

    /// <summary>Traces that a path's or container's move is being prepared.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The item's kind.</param>
    /// <param name="id">The item's id.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31787, Level = LogLevel.Debug,
        Message = "Preparing the promotion of {kind} {id} into workspace '{target}'")]
    public static partial IGenericMessage PreparingDataStoreItem(ILogger<T> logger, string kind, Guid id, string target);

    /// <summary>Traces that a path or container is made owned by the target workspace, in the unit of the promotion.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">The item's kind.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="target">The workspace it moves into.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31788, Level = LogLevel.Information,
        Message = "Moving {kind} '{name}' into workspace '{target}'")]
    public static partial IGenericMessage MovingDataStoreItem(ILogger<T> logger, string kind, string name, string target);

    /// <summary>Reports that the caller could not be resolved, so the permission to update a data set cannot be judged.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31785, Level = LogLevel.Error,
        Message = "The caller could not be resolved, so the permission to update data set '{name}' cannot be judged",
        ClientMessage = "The caller could not be resolved")]
    public static partial IGenericMessage CallerUnresolved(ILogger<T> logger, string name);

    /// <summary>Reports that a data set cannot have its owner moved because its record holds no owner pair.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="implementation">The data set's kind.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31786, Level = LogLevel.Error,
        Message = "Data set '{name}' is of the kind '{implementation}', whose record holds no owner, so a promotion cannot move it",
        ClientMessage = "The data set '{name}' holds no owner, so it cannot be promoted")]
    public static partial IGenericMessage HoldsNoOwner(ILogger<T> logger, string name, string implementation);
}
