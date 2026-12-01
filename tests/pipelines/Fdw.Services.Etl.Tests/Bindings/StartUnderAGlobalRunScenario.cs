using Fdw.Operations.Data;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Tests.Shared;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What one scenario of StartUnderAGlobalRun.feature holds: the operational store, the run's job item, the request and the last answer.</summary>
internal sealed class StartUnderAGlobalRunScenario
{
    /// <summary>Gets the operational store the real tracker reads and writes.</summary>
    public ExecutionItemMemoryStore Store { get; } = new();

    /// <summary>Gets or sets the job item of the run that starts the child.</summary>
    public ExecutionItem? Run { get; set; }

    /// <summary>Gets or sets the stored request of a run, for the scenario that resolves its identity.</summary>
    public PipelineExecutionRequest? Request { get; set; }

    /// <summary>Gets or sets the answer of the last call.</summary>
    public IGenericResult? Last { get; set; }
}
