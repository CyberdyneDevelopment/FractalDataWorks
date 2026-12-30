using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The DisablePipeline policy type (FDW-9493). Disables the pipeline until a person enables it again; a run in flight finishes.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "DisablePipeline")]
public sealed class DisablePipelinePolicyType : PolicyTypeOptionBase<DisablePipelinePolicy, DisablePipelinePolicyFactory, DisablePipelinePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicyType"/> class.</summary>
    public DisablePipelinePolicyType()
        : base(
            "DisablePipeline",
            "Disable pipeline",
            "Disables the pipeline until a person enables it again; a run in flight finishes.",
            actsOn: ["PipelineRun", "ComponentRun", "RunQueue", "PipelineWatch"],
            actsAt: "OnFire",
            configurationFields: [])
    {
    }
}
