using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A read of a data set. Its subject record is <see cref="DataSetRead"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "DataSetRead")]
public sealed class DataSetReadEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetReadEvaluationSubject"/> class.</summary>
    public DataSetReadEvaluationSubject()
        : base(
            "DataSetRead",
            "A read of a data set.",
            carriesRun: false,
            attachesAt: ["DataSet"],
            recordType: typeof(DataSetRead),
            facts:
            [
        new EvaluationField("rowCount", EvaluationValueKinds.ByName("Count"), "rows", "How many rows the read returned."),
            ])
    {
    }
}
