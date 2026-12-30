using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.DevSession.Logging;

/// <summary>
/// MessageLogging for the workspace coordinator (strand concurrency within one session).
/// EventId range: 12050-12069 (trace/info), 92050-92069 (errors).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DEVSESSION")]
public static partial class WorkspaceCoordinatorLog<T>
{
    [MessageLogging(
        EventId = 12050,
        Level = LogLevel.Information,
        Message = "Fenced strand {strandId} in session {sessionId} over {pathCount} path(s)")]
    public static partial IGenericMessage StrandFenced(
        ILogger<T> logger,
        string strandId,
        Guid sessionId,
        int pathCount);

    [MessageLogging(
        EventId = 12051,
        Level = LogLevel.Information,
        Message = "Routed strand {strandId} to handler {handlerName}")]
    public static partial IGenericMessage StrandRouted(
        ILogger<T> logger,
        string strandId,
        string handlerName);

    [MessageLogging(
        EventId = 12052,
        Level = LogLevel.Information,
        Message = "Reconciled strand {strandId} in session {sessionId}")]
    public static partial IGenericMessage StrandReconciled(
        ILogger<T> logger,
        string strandId,
        Guid sessionId);

    [MessageLogging(
        EventId = 42050,
        Level = LogLevel.Warning,
        Message = "Strand {strandId} cannot be fenced: its paths overlap those already claimed by strand {conflictingStrandId}")]
    public static partial IGenericMessage ScopeOverlap(
        ILogger<T> logger,
        string strandId,
        string conflictingStrandId);

    [MessageLogging(
        EventId = 42051,
        Level = LogLevel.Warning,
        Message = "Strand {strandId} is already fenced in session {sessionId}")]
    public static partial IGenericMessage StrandAlreadyFenced(
        ILogger<T> logger,
        string strandId,
        Guid sessionId);

    [MessageLogging(
        EventId = 32052,
        Level = LogLevel.Warning,
        Message = "No strand {strandId} in session {sessionId}")]
    public static partial IGenericMessage StrandNotFound(
        ILogger<T> logger,
        string strandId,
        Guid sessionId);

    [MessageLogging(
        EventId = 92053,
        Level = LogLevel.Error,
        Message = "No registered StrandHandlers option can handle strand {strandId}")]
    public static partial IGenericMessage NoHandlerForStrand(
        ILogger<T> logger,
        string strandId);

    [MessageLogging(
        EventId = 42054,
        Level = LogLevel.Warning,
        Message = "Strand {strandId} is in terminal state {state} and cannot be reconciled")]
    public static partial IGenericMessage StrandIsTerminal(
        ILogger<T> logger,
        string strandId,
        string state);

    [MessageLogging(
        EventId = 22055,
        Level = LogLevel.Warning,
        Message = "A scope request must claim at least one path (strand {strandId})")]
    public static partial IGenericMessage EmptyScope(
        ILogger<T> logger,
        string strandId);

    [MessageLogging(
        EventId = 92056,
        Level = LogLevel.Error,
        Message = "Required strand state '{stateName}' is not registered in StrandStates")]
    public static partial IGenericMessage StrandStateNotRegistered(
        ILogger<T> logger,
        string stateName);
}
