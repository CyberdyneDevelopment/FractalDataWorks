using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>A row read with a description holds none of the columns the description was gathered into.</summary>
[TypeOption(typeof(DescriptionsResultCodes), "DescriptionGatheredColumnMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DescriptionGatheredColumnMissingCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionGatheredColumnMissingCode"/> class.</summary>
    public DescriptionGatheredColumnMissingCode()
        : base(91401, "DescriptionGatheredColumnMissing",
            ResultSeverities.ByName("Error"),
            "The row read for the {type} description of {thingId} holds no '{column}' column, so its description cannot be read",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
