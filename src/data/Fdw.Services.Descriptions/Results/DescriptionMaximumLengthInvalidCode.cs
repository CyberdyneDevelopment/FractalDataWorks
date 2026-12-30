using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>The description length limit is not a whole number of 0 or more, or none is stated or declared (FDW-8303). Nothing is saved: a bad limit is never read as no limit.</summary>
[TypeOption(typeof(DescriptionsResultCodes), "DescriptionMaximumLengthInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DescriptionMaximumLengthInvalidCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionMaximumLengthInvalidCode"/> class.</summary>
    public DescriptionMaximumLengthInvalidCode()
        : base(61403, "DescriptionMaximumLengthInvalid",
            ResultSeverities.ByName("Error"),
            "The setting {setting} must be a whole number of 0 or more, 0 meaning no limit, and it is '{value}'",
            isRetryable: false)
    {
    }
}
