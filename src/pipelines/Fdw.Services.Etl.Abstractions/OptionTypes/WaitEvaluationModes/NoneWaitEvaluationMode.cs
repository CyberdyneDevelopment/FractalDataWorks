using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>The level states that it has no evaluations, and no alert is raised for it.</summary>
[TypeOption(typeof(WaitEvaluationModes), "None")]
public sealed class NoneWaitEvaluationMode : WaitEvaluationModeBase
{
    /// <inheritdoc/>
    public override IReadOnlyList<string> Levels { get; } = [WaitEvaluationOwners.Server, WaitEvaluationOwners.Pipeline, WaitEvaluationOwners.Schedule];

    /// <summary>Initializes a new instance of the <see cref="NoneWaitEvaluationMode"/> class.</summary>
    public NoneWaitEvaluationMode() : base("None", "The level states that it has no evaluations, and no alert is raised for it.", inheritsFromParent: false, statesEvaluations: false)
    {
    }
}
