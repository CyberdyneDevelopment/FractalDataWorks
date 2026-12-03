using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>
/// A thing was saved and its system-owned description, written after it in a unit of its own, was not (FDW-8411). The thing stays saved; sending the same
/// change again writes the description. The cause is the inner result.
/// </summary>
[TypeOption(typeof(DescriptionsResultCodes), "DescriptionNotWrittenAfterOwner", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DescriptionNotWrittenAfterOwnerCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionNotWrittenAfterOwnerCode"/> class.</summary>
    public DescriptionNotWrittenAfterOwnerCode()
        : base(91403, "DescriptionNotWrittenAfterOwner",
            ResultSeverities.ByName("Error"),
            "The {type} {thingId} was saved, and its description was not; send the same change again to write the description",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
