using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>A run lookup that answers what a test states and counts each lookup, with the run it was made for.</summary>
internal sealed class CountingLookup : IUnrecordedContainerLookup
{
    public int Calls { get; private set; }

    public Guid? LastRun { get; private set; }

    public Func<CancellationToken, Task<IGenericResult<IDataContainer>>>? Answer { get; set; }

    public Task<IGenericResult<IDataContainer>> Resolve(
        Guid executionId, string dataStoreName, string pathName, string containerName, IGenericResult<IDataContainer> recorded, CancellationToken cancellationToken)
    {
        Calls++;
        LastRun = executionId;
        return Answer is { } answer ? answer(cancellationToken) : throw new InvalidOperationException("A test states the lookup's answer before it calls.");
    }
}
