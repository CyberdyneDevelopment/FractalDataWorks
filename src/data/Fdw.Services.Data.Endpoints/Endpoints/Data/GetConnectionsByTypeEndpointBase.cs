using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for retrieving connections of a specific type.
/// </summary>
public abstract class GetConnectionsByTypeEndpointBase : CrudGetEndpointBase<GetConnectionsByTypeRequest, List<ConnectionByTypeDto>>
{
    private readonly IConnectionConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="GetConnectionsByTypeEndpointBase"/> class.</summary>
    protected GetConnectionsByTypeEndpointBase(ILogger<GetConnectionsByTypeEndpointBase> logger, IConnectionConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "connection-types";

    /// <summary>Gets the authorization policy for read access.</summary>
    protected override string ReadPolicy => "connections:read";

    /// <summary>Returns the connection type as the resource identifier.</summary>
    protected override string GetResourceIdentifier(GetConnectionsByTypeRequest request) => request.TypeName;

    /// <summary>Finds all connections of the specified type.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<ConnectionByTypeDto>?>> FindByIdentifier(GetConnectionsByTypeRequest request, CancellationToken ct)
    {
        var allResult = await _provider.Get(ct).ConfigureAwait(false);
        if (!allResult.HasSucceeded(out var all))
            return allResult.PassUp<List<ConnectionByTypeDto>?>();
        var allConnections = all!;
        var connections = allConnections
            .Where(c => string.Equals(c.Implementation, request.TypeName, StringComparison.OrdinalIgnoreCase))
            .Select(MapToDto)
            .ToList();

        return Result<List<ConnectionByTypeDto>?>.Succeeded(connections);
    }

    /// <summary>Maps a connection configuration to a connection by type DTO.</summary>
    protected virtual ConnectionByTypeDto MapToDto(IConnectionImplementationConfiguration connection)
    {
        return new ConnectionByTypeDto
        {
            Name = connection.Name,
            ConnectionType = connection.Implementation
        };
    }
}
