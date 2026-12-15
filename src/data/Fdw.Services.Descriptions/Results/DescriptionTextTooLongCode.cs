using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>A description is longer than the length limit in force (FDW-8303): nothing of it is saved.</summary>
[TypeOption(typeof(DescriptionsResultCodes), "DescriptionTextTooLong", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DescriptionTextTooLongCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionTextTooLongCode"/> class.</summary>
    public DescriptionTextTooLongCode()
        : base(21409, "DescriptionTextTooLong",
            ResultSeverities.ByName("Error"),
            "The {type} description of {thingId} in {language} has {length} characters, and a description may have {maximum}",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
