using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>Where an ExecutionMonitor evaluation's expected run time comes from (FDW-9502): Stated by the evaluation, or computed from the History of the pipeline's runs.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ExpectationSourceBase), typeof(IExpectationSource), typeof(ExpectationSources))]
public abstract partial class ExpectationSources : TypeCollectionBase<ExpectationSourceBase, IExpectationSource>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
