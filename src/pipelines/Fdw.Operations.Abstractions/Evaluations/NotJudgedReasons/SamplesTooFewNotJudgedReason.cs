using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Fewer samples are kept than the evaluation needs to compute its limits.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "SamplesTooFew")]
public sealed class SamplesTooFewNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="SamplesTooFewNotJudgedReason"/> class.</summary>
    public SamplesTooFewNotJudgedReason()
        : base("SamplesTooFew", "Fewer samples are kept than the evaluation needs to compute its limits.")
    {
    }
}
