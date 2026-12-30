using Fdw.Collections;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;

/// <summary>How a quality check of a data set ended (FDW-9497): the outcome kept in each check's record.</summary>
public interface IQualityCheckOutcome : ITypeOption<int, IQualityCheckOutcome>
{
    /// <summary>Gets a value indicating whether the check judged the rows; a check that did not counts every row as skipped.</summary>
    bool IsJudged { get; }
}
