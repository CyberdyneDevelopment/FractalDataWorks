using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>{Kind} '{Subject}' already has evaluation '{Evaluation}' attached.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationLinkExists", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationLinkExistsCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationLinkExistsCode"/> class.</summary>
    public EvaluationLinkExistsCode()
        : base(
            41001,
            "EvaluationLinkExists",
            ResultSeverities.ByName("Error"),
            "{Kind} '{Subject}' already has evaluation '{Evaluation}' attached",
            isRetryable: false)
    {
    }
}
