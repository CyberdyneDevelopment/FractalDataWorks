using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The base of every kind of node the map knows.</summary>
[ExcludeFromCodeCoverage]
public abstract class MapKindOptionBase : TypeOptionBase<MapKindOptionBase>, IMapKindOption
{
    /// <summary>Initializes a new instance of the <see cref="MapKindOptionBase"/> class.</summary>
    /// <param name="name">The kind, as the string a node carries.</param>
    protected MapKindOptionBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public string NodeId(Guid id) => MapNodeIds.Other(Name, id);

    /// <inheritdoc />
    /// <remarks>A kind with no domain table of its own answers <c>MapSearchUnavailable</c>; the kinds the summary counts override this.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<int?>>(Failure.From(WorkspacesResultCodes.ByName("MapSearchUnavailable"), logger, ResultDetails.Create("kind", Name)));
}
