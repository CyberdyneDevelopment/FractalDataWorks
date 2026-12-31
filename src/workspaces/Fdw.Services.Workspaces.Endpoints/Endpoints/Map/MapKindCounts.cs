using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Counts a kind from its domain table, through the option of that kind.</summary>
/// <remarks>
/// A count from a domain table is one query for the total. Connections, quality rules and schedules (<see cref="PlatformKinds"/>) are the
/// platform's own members: the map does not draw them, so no selection holds them and a scope narrower than everything has no such count to give.
/// </remarks>
internal sealed class MapKindCounts
{
    private readonly MapCountProviders _providers;

    /// <summary>Initializes the domain lists.</summary>
    /// <param name="providers">The domain lists.</param>
    public MapKindCounts(MapCountProviders providers)
    {
        _providers = providers;
    }

    /// <summary>Gets the kinds no selection holds, in the order a client lists them.</summary>
    public static IReadOnlyList<string> PlatformKinds { get; } = [MapKinds.Connection, MapKinds.QualityRule, MapKinds.Schedule];

    /// <summary>Counts a kind from its domain table.</summary>
    /// <param name="kind">The kind, as the string a node carries.</param>
    /// <param name="logger">Records the refusal of a kind no option holds or that has no domain table.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The total, the failure of the read, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<int?>> Count(string kind, ILogger logger, CancellationToken cancellationToken = default)
    {
        var option = MapKindOptions.ByName(kind);
        return ReferenceEquals(option, MapKindOptions.NotFound)
            ? Task.FromResult<Result<int?>>(Failure.From(WorkspacesResultCodes.ByName("MapKindUnknown"), logger, ResultDetails.Create("kind", kind)))
            : option.Count(_providers, logger, cancellationToken);
    }
}
