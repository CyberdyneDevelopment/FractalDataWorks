using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>The number of rows a data set holds: the rule RowCountInRange. The limits are conditions on rowCount. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityRowCountInRange")]
public sealed class QualityRowCountInRangeEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityRowCountInRangeEvaluationType"/> class.</summary>
    public QualityRowCountInRangeEvaluationType()
        : base("QualityRowCountInRange", "The number of rows a data set holds: the rule RowCountInRange. The limits are conditions on rowCount.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.RowCount(input);
}
