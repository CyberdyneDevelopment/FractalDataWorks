using System;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// How a write of several held items ends one of them (<see cref="IExecutionTracker.Write"/>): the same end <see cref="IExecutionTracker.Close(HeldExecutionItem, IExecutionStateType, DateTimeOffset, string?, string?, System.Threading.CancellationToken)"/>
/// writes.
/// </summary>
/// <param name="FinalState">The terminal state the item ends in; a state that is not terminal is refused.</param>
/// <param name="CompletedAt">When the item ended, as the caller took it; an end time that is not stated is refused.</param>
/// <param name="ResultCode">The result code.</param>
/// <param name="ResultMessage">The result message, which is also the message of the item's last <c>StateChange</c> event.</param>
public sealed record ExecutionItemEnd(IExecutionStateType FinalState, DateTimeOffset CompletedAt, string? ResultCode, string? ResultMessage);
