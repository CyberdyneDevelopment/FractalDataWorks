using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>What the policy domain writes (FDW-9493).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("POLICIES")]
public static partial class PolicyLog<T>
{
    /// <summary>A policy was built from its configuration.</summary>
    [MessageLogging(EventId = 11930, Level = LogLevel.Debug, Message = "Built the {type} policy '{policy}' ({policyId})")]
    public static partial IGenericMessage PolicyBuilt(ILogger<T> logger, string type, string policy, Guid policyId);

    /// <summary>A policy acted on a rule that fired.</summary>
    [MessageLogging(EventId = 11931, Level = LogLevel.Information, Message = "The {type} policy '{policy}' ({policyId}) acted on evaluation '{evaluation}' rule {rule}, fired on {subjectKind} '{subjectName}'")]
    public static partial IGenericMessage PolicyActed(ILogger<T> logger, string type, string policy, Guid policyId, string evaluation, int rule, string subjectKind, string subjectName);

    /// <summary>A policy opened a hold or a pause.</summary>
    [MessageLogging(EventId = 11932, Level = LogLevel.Information, Message = "Hold {holdId} of policy {policyId} opened on {subjectKind} {subjectId}, until {heldUntil}")]
    public static partial IGenericMessage HoldOpened(ILogger<T> logger, Guid holdId, Guid policyId, string subjectKind, Guid subjectId, DateTimeOffset? heldUntil);

    /// <summary>A policy found its hold already open, so it opened none.</summary>
    [MessageLogging(EventId = 11933, Level = LogLevel.Debug, Message = "Policy {policyId} already holds {subjectKind} {subjectId}; no hold opened")]
    public static partial IGenericMessage HoldAlreadyOpen(ILogger<T> logger, Guid policyId, string subjectKind, Guid subjectId);

    /// <summary>A person released the holds of a policy.</summary>
    [MessageLogging(EventId = 11934, Level = LogLevel.Information, Message = "{releasedBy} released {count} hold(s) of policy {policyId}")]
    public static partial IGenericMessage HoldsReleased(ILogger<T> logger, Guid policyId, int count, string releasedBy);

    /// <summary>A policy was looked up for an act.</summary>
    [MessageLogging(EventId = 11935, Level = LogLevel.Debug, Message = "Reading policy {policyId} to act on evaluation '{evaluation}'")]
    public static partial IGenericMessage PolicyReading(ILogger<T> logger, Guid policyId, string evaluation);

    /// <summary>The host states no operational store, so the holds cannot be kept or read.</summary>
    [MessageLogging(EventId = 61930, Level = LogLevel.Error, Message = "The host states no operational store, so the holds and pauses of policies cannot be kept or read", ClientMessage = "The host states no operational store, so the holds and pauses of policies cannot be kept or read")]
    public static partial IGenericMessage HoldStoreNotStated(ILogger<T> logger);

    /// <summary>The host registered the policy types and nothing registered the descriptions writer.</summary>
    [MessageLogging(EventId = 61931, Level = LogLevel.Critical,
        Message = "The policy types are registered but nothing registered IDescriptionWriter, which the policy provider writes each policy's description with in the unit of the write; register the Descriptions service type (Fdw.Services.Descriptions, DescriptionServiceTypes); the host does not start",
        ClientMessage = "The policy types need the Descriptions service type to be registered, and it is not")]
    public static partial IGenericMessage DescriptionWriterNotRegistered(ILogger<T> logger);

    /// <summary>A hold was not written.</summary>
    [MessageLogging(EventId = 71930, Level = LogLevel.Error, Message = "Hold {holdId} was not kept: {reason}", ClientMessage = "Hold {holdId} was not kept")]
    public static partial IGenericMessage HoldNotKept(ILogger<T> logger, Guid holdId, string? reason);

    /// <summary>The holds were not read.</summary>
    [MessageLogging(EventId = 71931, Level = LogLevel.Error, Message = "The holds and pauses of policies were not read: {reason}", ClientMessage = "The holds and pauses of policies were not read")]
    public static partial IGenericMessage HoldsNotRead(ILogger<T> logger, string? reason);
}
