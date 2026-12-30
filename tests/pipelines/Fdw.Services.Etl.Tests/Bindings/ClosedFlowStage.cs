using System;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A stage the flow reporter asked the tracker to close: the execution, the state it ends in, the end time it states, its code and its text (FDW-9639).</summary>
internal sealed record ClosedFlowStage(Guid ItemId, IExecutionStateType State, DateTimeOffset CompletedAt, string? Code, string? Message);
