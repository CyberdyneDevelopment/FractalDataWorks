using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>Looks a table that is not recorded up for a pipeline run (FDW-7988); <see cref="UnrecordedContainerLookup"/> is the one implementation.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IUnrecordedContainerLookup
{
    /// <summary>Looks a table up for a run.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="dataStoreName">The data store.</param>
    /// <param name="pathName">The path, by name.</param>
    /// <param name="containerName">The table.</param>
    /// <param name="recorded">What the recorded read answered: the answer for a table the judgment refuses.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The container, built for the run; or why it cannot be used.</returns>
    Task<Result<IDataContainer>> Resolve(
        Guid executionId, string dataStoreName, string pathName, string containerName, Result<IDataContainer> recorded, CancellationToken cancellationToken);
}
