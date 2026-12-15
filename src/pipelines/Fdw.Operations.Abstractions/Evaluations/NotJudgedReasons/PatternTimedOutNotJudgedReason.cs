using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The pattern took longer to match a value than the evaluation allows, so the rows were not judged.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "PatternTimedOut")]
public sealed class PatternTimedOutNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="PatternTimedOutNotJudgedReason"/> class.</summary>
    public PatternTimedOutNotJudgedReason()
        : base("PatternTimedOut", "The pattern took longer to match a value than the evaluation allows.")
    {
    }
}
