using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;

/// <summary>How a quality check of a data set ended (FDW-9497).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(QualityCheckOutcomeBase), typeof(IQualityCheckOutcome), typeof(QualityCheckOutcomes))]
public abstract partial class QualityCheckOutcomes : TypeCollectionBase<QualityCheckOutcomeBase, IQualityCheckOutcome>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
