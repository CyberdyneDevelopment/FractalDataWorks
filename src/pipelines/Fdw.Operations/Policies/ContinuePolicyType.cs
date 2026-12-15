using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The Continue policy type (FDW-9493). Goes on and does nothing else; the rule is reported as matched.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "Continue")]
public sealed class ContinuePolicyType : PolicyTypeOptionBase<ContinuePolicy, ContinuePolicyFactory, ContinuePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ContinuePolicyType"/> class.</summary>
    public ContinuePolicyType()
        : base(
            "Continue",
            "Continue",
            "Goes on and does nothing else; the rule is reported as matched.",
            actsOn: ["PipelineRun", "ComponentRun", "RunQueue", "ScheduleFire", "DataSetRead", "ConnectionCheck", "PipelineWatch", "ScheduleWatch"],
            actsAt: "OnFire",
            configurationFields: [])
    {
    }
}
