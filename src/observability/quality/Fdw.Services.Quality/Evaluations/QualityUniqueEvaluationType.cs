using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>Rows whose field repeats a value another row has: the rule Unique. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityUnique")]
public sealed class QualityUniqueEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
        new EvaluationField("violations", typeof(long), "rows", "Rows that share the field value with another row."),
    ];

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration("FieldName", typeof(string), true, false, "The field the rule reads."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityUniqueEvaluationType"/> class.</summary>
    public QualityUniqueEvaluationType()
        : base("QualityUnique", "Rows whose field repeats a value another row has: the rule Unique.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.Unique(input);
}
