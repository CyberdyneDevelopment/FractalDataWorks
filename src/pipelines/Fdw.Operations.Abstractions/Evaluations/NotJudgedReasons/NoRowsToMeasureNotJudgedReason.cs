using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The subject holds no rows, so a share of its rows cannot be measured.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "NoRowsToMeasure")]
public sealed class NoRowsToMeasureNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="NoRowsToMeasureNotJudgedReason"/> class.</summary>
    public NoRowsToMeasureNotJudgedReason()
        : base("NoRowsToMeasure", "The subject holds no rows, so there is no share to measure.")
    {
    }
}
