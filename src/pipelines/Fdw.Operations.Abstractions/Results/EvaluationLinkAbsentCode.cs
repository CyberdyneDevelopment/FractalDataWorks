using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>{Kind} '{Subject}' does not have evaluation '{Evaluation}' attached.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationLinkAbsent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationLinkAbsentCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationLinkAbsentCode"/> class.</summary>
    public EvaluationLinkAbsentCode()
        : base(
            31004,
            "EvaluationLinkAbsent",
            ResultSeverities.ByName("Error"),
            "{Kind} '{Subject}' does not have evaluation '{Evaluation}' attached",
            isRetryable: false)
    {
    }
}
