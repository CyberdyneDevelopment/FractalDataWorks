using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Hosts;

/// <summary>The data store of this host's runs, run requests, audit, execution and quality rows (FDW-10819).</summary>
public sealed class HostOperationalStores : IOperationalStores
{
    private readonly IHostPipelineRuns _runs;

    /// <summary>Initializes a new instance of the <see cref="HostOperationalStores"/> class.</summary>
    /// <param name="runs">The host's pipeline runs.</param>
    public HostOperationalStores(IHostPipelineRuns runs) => _runs = runs;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<string>>> Names(CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IReadOnlyList<string>>>(
            Result<IReadOnlyList<string>>.Succeeded(_runs.OperationalConnection is { Length: > 0 } store ? [store] : []));
}
