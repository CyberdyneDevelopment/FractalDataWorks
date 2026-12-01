using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>A description is searched by a comparison its parts cannot answer.</summary>
[TypeOption(typeof(DescriptionsResultCodes), "DescriptionSearchUnsupported", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DescriptionSearchUnsupportedCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionSearchUnsupportedCode"/> class.</summary>
    public DescriptionSearchUnsupportedCode()
        : base(21408, "DescriptionSearchUnsupported",
            ResultSeverities.ByName("Error"),
            "A description cannot be searched by '{match}'; it is searched by contains, starts with or equal",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
