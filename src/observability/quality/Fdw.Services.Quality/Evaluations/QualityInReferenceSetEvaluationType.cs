using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>Rows whose field is not in an allowed set: the rule InReferenceSet. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityInReferenceSet")]
public sealed class QualityInReferenceSetEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
        new EvaluationField("violations", typeof(long), "rows", "Rows where the field is not one of the allowed values."),
    ];

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration("FieldName", typeof(string), true, false, "The field the rule reads."),
        new EvaluationParameterDeclaration("AllowedValues", typeof(string), true, true, "The allowed values, in order."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluationType"/> class.</summary>
    public QualityInReferenceSetEvaluationType()
        : base("QualityInReferenceSet", "Rows whose field is not in an allowed set: the rule InReferenceSet.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.InReferenceSet(input);
}
