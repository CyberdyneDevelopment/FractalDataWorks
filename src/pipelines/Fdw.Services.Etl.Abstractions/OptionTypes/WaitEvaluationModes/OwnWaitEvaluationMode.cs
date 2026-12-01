using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>The level states evaluations of its own, and the evaluations of the levels above it do not apply to it.</summary>
[TypeOption(typeof(WaitEvaluationModes), "Own")]
public sealed class OwnWaitEvaluationMode : WaitEvaluationModeBase
{
    /// <inheritdoc/>
    public override IReadOnlyList<string> Levels { get; } = [WaitEvaluationOwners.Server, WaitEvaluationOwners.Pipeline, WaitEvaluationOwners.Schedule];

    /// <summary>Initializes a new instance of the <see cref="OwnWaitEvaluationMode"/> class.</summary>
    public OwnWaitEvaluationMode() : base("Own", "The level states evaluations of its own, and the evaluations of the levels above it do not apply to it.", inheritsFromParent: false, statesEvaluations: true)
    {
    }
}
