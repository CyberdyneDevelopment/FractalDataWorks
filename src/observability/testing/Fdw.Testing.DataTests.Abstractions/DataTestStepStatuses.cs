using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The step statuses.</summary>
[TypeCollection(typeof(DataTestStepStatusBase), typeof(IDataTestStepStatus), typeof(DataTestStepStatuses))]
public abstract partial class DataTestStepStatuses : TypeCollectionBase<DataTestStepStatusBase, IDataTestStepStatus>
{
}
