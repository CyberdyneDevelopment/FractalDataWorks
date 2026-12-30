using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The subject was judged and no rule fired.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(JudgmentOutcomes), "NotFired")]
public sealed class NotFiredJudgmentOutcome : JudgmentOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="NotFiredJudgmentOutcome"/> class.</summary>
    public NotFiredJudgmentOutcome()
        : base("NotFired", "The subject was judged and no rule fired.")
    {
    }
}
