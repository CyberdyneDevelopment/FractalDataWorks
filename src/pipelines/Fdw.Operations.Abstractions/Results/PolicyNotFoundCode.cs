using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>No policy has the Id (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyNotFoundCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyNotFoundCode"/> class.</summary>
    public PolicyNotFoundCode()
        : base(
            31010,
            "PolicyNotFound",
            ResultSeverities.ByName("Error"),
            "No policy {PolicyId} was found",
            isRetryable: false)
    {
    }
}
