using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>The host registered no service a policy type acts through (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyServiceMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyServiceMissingCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyServiceMissingCode"/> class.</summary>
    public PolicyServiceMissingCode()
        : base(
            60014,
            "PolicyServiceMissing",
            ResultSeverities.ByName("Error"),
            "The host registered no {Service}, so the {PolicyType} policy '{Policy}' of evaluation '{Evaluation}' cannot act",
            isRetryable: false)
    {
    }
}
