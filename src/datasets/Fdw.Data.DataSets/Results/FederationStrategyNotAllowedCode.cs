using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A federation strategy, or values of its options, on a data set whose sources do not span data stores: only a Federated data set has them (FDW-6807). Caller-input validation
/// failure — HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "FederationStrategyNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class FederationStrategyNotAllowedCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FederationStrategyNotAllowedCode"/> class.
    /// </summary>
    public FederationStrategyNotAllowedCode()
        : base(20004, "FederationStrategyNotAllowed",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' create/update rejected: its sources do not span data stores, so it takes no federationStrategy and no federationOptions",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
