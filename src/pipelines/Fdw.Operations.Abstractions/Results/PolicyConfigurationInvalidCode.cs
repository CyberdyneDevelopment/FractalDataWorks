using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A policy's configuration is refused by its type's validator (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyConfigurationInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyConfigurationInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyConfigurationInvalidCode"/> class.</summary>
    public PolicyConfigurationInvalidCode()
        : base(
            20024,
            "PolicyConfigurationInvalid",
            ResultSeverities.ByName("Error"),
            "The configuration of policy '{Policy}' of type '{PolicyType}' is refused: {Reason}",
            isRetryable: false)
    {
    }
}
