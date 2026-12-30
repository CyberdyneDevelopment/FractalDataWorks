using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A rule of the evaluation held, and its policy was asked to act.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(JudgmentOutcomes), "Fired")]
public sealed class FiredJudgmentOutcome : JudgmentOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="FiredJudgmentOutcome"/> class.</summary>
    public FiredJudgmentOutcome()
        : base("Fired", "A rule of the evaluation held, and its policy was asked to act.")
    {
    }
}
