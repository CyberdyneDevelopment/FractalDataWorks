using Fdw.Operations.Abstractions.Execution;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A stage the flow reporter asked the tracker to create: what it stated and the held parent it was created under (FDW-9639).</summary>
internal sealed record OpenedFlowStage(ExecutionItemStart Start, HeldExecutionItem? Parent);
