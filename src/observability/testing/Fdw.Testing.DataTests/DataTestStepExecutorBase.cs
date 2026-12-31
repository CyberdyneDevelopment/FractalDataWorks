using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests;

/// <summary>Base of the step executors.</summary>
public abstract class DataTestStepExecutorBase : TypeOptionBase<DataTestStepExecutorBase>, IDataTestStepExecutor
{
    /// <summary>Initializes a new instance of the <see cref="DataTestStepExecutorBase"/> class.</summary>
    /// <param name="name">The executor's name in the collection.</param>
    /// <param name="stepType">The type of step it runs.</param>
    protected DataTestStepExecutorBase(string name, Type stepType)
        : base(name)
    {
        StepType = stepType;
    }

    /// <inheritdoc />
    public Type StepType { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default);
}
