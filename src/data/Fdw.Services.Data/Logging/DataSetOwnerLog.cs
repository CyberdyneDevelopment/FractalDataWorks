using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Source-generated logging methods for the check of a data set's owner (FDW-8785).</summary>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetOwnerLog
{
    /// <summary>Traces that the owner a write states is being checked.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="kind">The stated owner's kind.</param>
    /// <param name="ownerId">The stated owner's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31771, Level = LogLevel.Debug,
        Message = "Checking the owner {kind} {ownerId} stated for data set '{name}'")]
    public static partial IGenericMessage Checking(ILogger logger, string name, string kind, Guid ownerId);

    /// <summary>Traces that the owner a write states is the one the data set already has, so it is not judged again.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="kind">The owner's kind.</param>
    /// <param name="ownerId">The owner's id.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31772, Level = LogLevel.Debug,
        Message = "The owner {kind} {ownerId} stated for data set '{name}' is the one it has: it is not checked again")]
    public static partial IGenericMessage Unchanged(ILogger logger, string name, string kind, Guid ownerId);
}
