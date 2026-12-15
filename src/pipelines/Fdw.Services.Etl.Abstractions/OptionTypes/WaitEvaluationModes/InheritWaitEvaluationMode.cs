using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>The level states no evaluations and takes those of the level above it.</summary>
[TypeOption(typeof(WaitEvaluationModes), "Inherit")]
public sealed class InheritWaitEvaluationMode : WaitEvaluationModeBase
{
    /// <inheritdoc/>
    public override IReadOnlyList<string> Levels { get; } = [WaitEvaluationOwners.Pipeline, WaitEvaluationOwners.Schedule];

    /// <summary>Initializes a new instance of the <see cref="InheritWaitEvaluationMode"/> class.</summary>
    public InheritWaitEvaluationMode() : base("Inherit", "The level states no evaluations and takes those of the level above it.", inheritsFromParent: true, statesEvaluations: false)
    {
    }
}
