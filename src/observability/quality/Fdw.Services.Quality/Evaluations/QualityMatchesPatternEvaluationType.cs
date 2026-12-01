using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>Rows whose field does not match a pattern: the rule MatchesPattern. A quality rule of this kind is an evaluation of this type on a data set (FDW-3935).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "QualityMatchesPattern")]
public sealed class QualityMatchesPatternEvaluationType : QualityEvaluationTypeBase
{
    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField("rowCount", typeof(long), "rows", "Rows the check read."),
        new EvaluationField("violations", typeof(long), "rows", "Rows where the field does not match the pattern."),
    ];

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration("FieldName", typeof(string), true, false, "The field the rule reads."),
        new EvaluationParameterDeclaration("Pattern", typeof(string), true, false, "The regular expression the field must match."),
    ];

    /// <summary>Initializes a new instance of the <see cref="QualityMatchesPatternEvaluationType"/> class.</summary>
    public QualityMatchesPatternEvaluationType()
        : base("QualityMatchesPattern", "Rows whose field does not match a pattern: the rule MatchesPattern.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc/>
    public override IGenericResult<IReadOnlyDictionary<string, object?>> Measure(QualityMeasureInput input) => QualityMeasures.MatchesPattern(input);
}
