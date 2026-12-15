using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The evaluation type does not judge this subject.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "SubjectNotJudged")]
public sealed class SubjectNotJudgedNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="SubjectNotJudgedNotJudgedReason"/> class.</summary>
    public SubjectNotJudgedNotJudgedReason()
        : base("SubjectNotJudged", "The evaluation type does not judge this subject.")
    {
    }
}
