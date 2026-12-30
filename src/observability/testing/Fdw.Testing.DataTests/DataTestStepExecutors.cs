using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests;

/// <summary>The step executors, one for each type of step that can be run.</summary>
[TypeCollection(typeof(DataTestStepExecutorBase), typeof(IDataTestStepExecutor), typeof(DataTestStepExecutors))]
public abstract partial class DataTestStepExecutors : TypeCollectionBase<DataTestStepExecutorBase, IDataTestStepExecutor>
{
}
