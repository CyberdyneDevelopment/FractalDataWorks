using Fdw.Collections;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;

/// <summary>Base class for the options of <see cref="QualityCheckOutcomes"/> (FDW-9497), using the CRTP pattern.</summary>
public abstract class QualityCheckOutcomeBase : TypeOptionBase<QualityCheckOutcomeBase>, IQualityCheckOutcome
{
    /// <summary>Initializes a new instance of the <see cref="QualityCheckOutcomeBase"/> class.</summary>
    /// <param name="name">The outcome's name, as each check's record keeps it.</param>
    /// <param name="isJudged">Whether a check with this outcome judged the rows.</param>
    /// <param name="description">What the outcome says, as the console shows it.</param>
    protected QualityCheckOutcomeBase(string name, bool isJudged, string description)
        : base(name, name, description, "QualityCheckOutcomes")
    {
        IsJudged = isJudged;
    }

    /// <inheritdoc/>
    public bool IsJudged { get; }
}
