using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>Rows an expression flags: the rule CustomExpression. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityCustomExpression")]
public sealed class QualityCustomExpressionEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
        new EvaluationField("violations", typeof(long), "rows", "Rows for which the expression holds."),
    ];

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration("Expression", typeof(string), true, false, "The expression evaluated for each row; a row for which it holds is a violation."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityCustomExpressionEvaluationType"/> class.</summary>
    public QualityCustomExpressionEvaluationType()
        : base("QualityCustomExpression", "Rows an expression flags: the rule CustomExpression.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.CustomExpression(input);
}
