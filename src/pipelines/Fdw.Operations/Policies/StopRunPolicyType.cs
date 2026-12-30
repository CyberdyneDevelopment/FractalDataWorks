using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The StopRun policy type (FDW-9493). Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "StopRun")]
public sealed class StopRunPolicyType : PolicyTypeOptionBase<StopRunPolicy, StopRunPolicyFactory, StopRunPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="StopRunPolicyType"/> class.</summary>
    public StopRunPolicyType()
        : base(
            "StopRun",
            "Stop run",
            "Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.",
            actsOn: ["PipelineRun", "ComponentRun"],
            actsAt: "OnFire",
            configurationFields: [])
    {
    }
}
