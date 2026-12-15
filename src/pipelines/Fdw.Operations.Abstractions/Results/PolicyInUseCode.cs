using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A policy a rule refers to cannot be deleted (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "PolicyInUse", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PolicyInUseCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PolicyInUseCode"/> class.</summary>
    public PolicyInUseCode()
        : base(
            41010,
            "PolicyInUse",
            ResultSeverities.ByName("Error"),
            "Policy '{Policy}' is referred to by {Usages} evaluation rule(s), so it cannot be deleted",
            isRetryable: false)
    {
    }
}
