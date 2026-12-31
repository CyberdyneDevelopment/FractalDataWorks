using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests;

/// <summary>
/// What runs one type of data test step. A keyword reads a step's line into its typed step; the executor of that type does it. An assembly that
/// adds a keyword adds the executors of its step types beside it, and both are found the same way.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataTestStepExecutor : ITypeOption<int, IDataTestStepExecutor>
{
    /// <summary>Gets the type of step this executor runs.</summary>
    Type StepType { get; }

    /// <summary>Runs a step.</summary>
    /// <param name="step">A step of <see cref="StepType"/>.</param>
    /// <param name="context">What the run reads through.</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>Success when the step holds; otherwise why it does not, or why it could not be run.</returns>
    Task<Result> Execute(IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default);
}
