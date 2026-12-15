using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An update states another type than the policy has (FDW-9493).</summary>
[TypeOption(typeof(OperationsResultCodes), "ImplementationChangeRefused", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ImplementationChangeRefusedCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ImplementationChangeRefusedCode"/> class.</summary>
    public ImplementationChangeRefusedCode()
        : base(
            20030,
            "ImplementationChangeRefused",
            ResultSeverities.ByName("Error"),
            "'{Name}' is of type '{Type}', and an update cannot change it to '{RequestedType}'; delete it and create a new one instead",
            isRetryable: false)
    {
    }
}
