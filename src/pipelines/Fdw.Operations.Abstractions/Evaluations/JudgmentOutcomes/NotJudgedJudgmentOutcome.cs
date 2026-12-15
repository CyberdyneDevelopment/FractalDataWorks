using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The evaluator could not judge the subject; the reason is kept with it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(JudgmentOutcomes), "NotJudged")]
public sealed class NotJudgedJudgmentOutcome : JudgmentOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="NotJudgedJudgmentOutcome"/> class.</summary>
    public NotJudgedJudgmentOutcome()
        : base("NotJudged", "The evaluator could not judge the subject; the reason is kept with it.")
    {
    }
}
