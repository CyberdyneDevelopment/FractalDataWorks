using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>
/// The row of a thing whose description a platform administrator writes under <c>SystemOwnedDescriptionAdministration</c> was not found on the thing's own unit,
/// so whose thing it is cannot be told (FDW-8411). Nothing is written.
/// </summary>
[TypeOption(typeof(DescriptionsResultCodes), "OwningRowNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class OwningRowNotFoundCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="OwningRowNotFoundCode"/> class.</summary>
    public OwningRowNotFoundCode()
        : base(91404, "OwningRowNotFound",
            ResultSeverities.ByName("Error"),
            "The row of the {type} {thingId} was not found in {container}, so whose it is cannot be told",
            isRetryable: false)
    {
    }
}
