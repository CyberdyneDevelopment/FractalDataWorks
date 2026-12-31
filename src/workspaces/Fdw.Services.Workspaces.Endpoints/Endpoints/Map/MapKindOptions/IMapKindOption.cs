using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One kind of node the map knows, and what the map does with an object of that kind.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IMapKindOption : ITypeOption<int, MapKindOptionBase>
{
    /// <summary>Gets the id the map's node for an object of this kind carries.</summary>
    /// <param name="id">The object's logical id.</param>
    /// <returns>The node id.</returns>
    string NodeId(Guid id);

    /// <summary>Counts the members of this kind from its domain table.</summary>
    /// <param name="providers">The domain lists.</param>
    /// <param name="logger">Records the refusal of a kind that has no domain table.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The total of the domain table (null when the store gave none), the failure of the read, or the refusal: a kind the summary does not
    /// count from a domain table has none to give.
    /// </returns>
    Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default);
}
