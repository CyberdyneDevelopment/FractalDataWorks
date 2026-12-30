using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions.Options;

/// <summary>The data set met the check.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(QualityCheckOutcomes), "Passed")]
public sealed class PassedQualityCheckOutcome : QualityCheckOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="PassedQualityCheckOutcome"/> class.</summary>
    public PassedQualityCheckOutcome()
        : base("Passed", isJudged: true, "The data set met the check.")
    {
    }
}
