using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>An attempt to connect through a connection. Its subject record is <see cref="ConnectionCheck"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "ConnectionCheck")]
public sealed class ConnectionCheckEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionCheckEvaluationSubject"/> class.</summary>
    public ConnectionCheckEvaluationSubject()
        : base(
            "ConnectionCheck",
            "An attempt to connect through a connection.",
            carriesRun: false,
            attachesAt: ["Connection"],
            recordType: typeof(ConnectionCheck),
            facts:
            [
        new EvaluationField("succeeded", EvaluationValueKinds.ByName("Flag"), "", "Whether the attempt connected."),
        new EvaluationField("latency", EvaluationValueKinds.ByName("Duration"), "time", "How long the probe took; none when the attempt never reached a probe."),
            ])
    {
    }
}
