using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The subject reports no value for the fact the evaluation measures, such as a connection check that never reached a probe (FDW-9501).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "FactNotMeasured")]
public sealed class FactNotMeasuredNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="FactNotMeasuredNotJudgedReason"/> class.</summary>
    public FactNotMeasuredNotJudgedReason()
        : base("FactNotMeasured", "The subject reports no value for the fact the evaluation measures.")
    {
    }
}
