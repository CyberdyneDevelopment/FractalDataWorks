using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Fewer runs are recorded than the evaluation needs to learn what to expect.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "HistoryTooShort")]
public sealed class HistoryTooShortNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="HistoryTooShortNotJudgedReason"/> class.</summary>
    public HistoryTooShortNotJudgedReason()
        : base("HistoryTooShort", "Fewer runs are recorded than the evaluation needs to learn what to expect.")
    {
    }
}
