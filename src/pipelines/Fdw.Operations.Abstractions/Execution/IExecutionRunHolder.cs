using System;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// The runs one kind of runner holds in this process. Each package that runs things registers its own holder, and the one
/// <see cref="IExecutionRunControl"/> hands a request to the holder of the run.
/// </summary>
public interface IExecutionRunHolder : IExecutionRunControl
{
    /// <summary>Whether the run is one this holder has running or waiting here.</summary>
    /// <param name="executionId">The run's execution item.</param>
    /// <returns><see langword="true"/> when this holder has the run.</returns>
    bool Holds(Guid executionId);
}
