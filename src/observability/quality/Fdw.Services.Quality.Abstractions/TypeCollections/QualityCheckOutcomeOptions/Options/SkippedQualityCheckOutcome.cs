using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions.Options;

/// <summary>The check is disabled, so it did not run.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(QualityCheckOutcomes), "Skipped")]
public sealed class SkippedQualityCheckOutcome : QualityCheckOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="SkippedQualityCheckOutcome"/> class.</summary>
    public SkippedQualityCheckOutcome()
        : base("Skipped", isJudged: false, "The check is disabled, so it did not run.")
    {
    }
}
