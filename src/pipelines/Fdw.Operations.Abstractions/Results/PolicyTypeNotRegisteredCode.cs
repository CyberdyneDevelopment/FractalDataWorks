using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A policy's type is not one of the PolicyTypes options this host registered (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyTypeNotRegistered", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyTypeNotRegisteredCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyTypeNotRegisteredCode"/> class.</summary>
    public PolicyTypeNotRegisteredCode()
        : base(
            60011,
            "PolicyTypeNotRegistered",
            ResultSeverities.ByName("Error"),
            "Policy '{Policy}' is of type '{PolicyType}', which this host has not registered",
            isRetryable: false)
    {
    }
}
