using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions.Options;

/// <summary>The check could not judge the rows; its record says why.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(QualityCheckOutcomes), "NotJudged")]
public sealed class NotJudgedQualityCheckOutcome : QualityCheckOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="NotJudgedQualityCheckOutcome"/> class.</summary>
    public NotJudgedQualityCheckOutcome()
        : base("NotJudged", isJudged: false, "The check could not judge the rows, and says why.")
    {
    }
}
