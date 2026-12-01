using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A data set as the subject of an evaluation; its link table is data.DataSetEvaluation.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "DataSet")]
public sealed class DataSetEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetEvaluationSubjectKind"/> class.</summary>
    public DataSetEvaluationSubjectKind()
        : base("DataSet", "A data set", "data", "DataSetEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("data.DataSet");
}
