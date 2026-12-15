using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The evaluation states an expression its evaluator cannot read.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "ExpressionNotSupported")]
public sealed class ExpressionNotSupportedNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="ExpressionNotSupportedNotJudgedReason"/> class.</summary>
    public ExpressionNotSupportedNotJudgedReason()
        : base("ExpressionNotSupported", "The evaluation states an expression its evaluator cannot read.")
    {
    }
}
