using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The ways a data test compares a row count (FDW-9686). A host adds its own as options of this collection.</summary>
[TypeCollection(typeof(DataTestRowCountComparisonBase), typeof(IDataTestRowCountComparison), typeof(DataTestRowCountComparisons))]
public abstract partial class DataTestRowCountComparisons : TypeCollectionBase<DataTestRowCountComparisonBase, IDataTestRowCountComparison>
{
}
