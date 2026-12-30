using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions.Options;

/// <summary>The data set did not meet the check.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(QualityCheckOutcomes), "Failed")]
public sealed class FailedQualityCheckOutcome : QualityCheckOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="FailedQualityCheckOutcome"/> class.</summary>
    public FailedQualityCheckOutcome()
        : base("Failed", isJudged: true, "The data set did not meet the check.")
    {
    }
}
