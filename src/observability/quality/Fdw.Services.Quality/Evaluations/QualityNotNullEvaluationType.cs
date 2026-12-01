using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>Rows whose field is null: the rule NotNull. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityNotNull")]
public sealed class QualityNotNullEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
        new EvaluationField("violations", typeof(long), "rows", "Rows where the field is null."),
    ];

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration("FieldName", typeof(string), true, false, "The field the rule reads."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityNotNullEvaluationType"/> class.</summary>
    public QualityNotNullEvaluationType()
        : base("QualityNotNull", "Rows whose field is null: the rule NotNull.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.NotNull(input);
}
