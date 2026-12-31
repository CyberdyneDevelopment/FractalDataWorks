using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for listing available DataStore types from the source-generated TypeCollection.
/// Enumerates all registered DataStoreTypes and maps each to a summary DTO.
/// </summary>
public abstract class ListDataStoreTypesEndpointBase : CrudListEndpointBase<DataStoreTypeSummaryPayload>
{
    /// <summary>Initializes a new instance of the <see cref="ListDataStoreTypesEndpointBase"/> class.</summary>
    protected ListDataStoreTypesEndpointBase(ILogger<ListDataStoreTypesEndpointBase> logger) : base(logger)
    {
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datastores/types";

    /// <summary>Gets the authorization policy for read access.</summary>
    protected override string ReadPolicy => "datastores:read";

    /// <summary>Gets the OpenAPI summary for this endpoint.</summary>
    protected override string EndpointSummary => "List available DataStore types";

    /// <summary>Gets the OpenAPI description for this endpoint.</summary>
    protected override string EndpointDescription =>
        "Returns a list of all available DataStore types registered via source-generated TypeCollections.";

    /// <summary>Loads all registered DataStore types as summary DTOs.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<List<DataStoreTypeSummaryPayload>>> LoadItems(CancellationToken ct)
    {
        var items = DataStoreTypes.All()
            .Select(t => new DataStoreTypeSummaryPayload
            {
                TypeName = t.Name,
                DisplayName = t.Name,
                Description = $"DataStore type: {t.Name}",
                Category = "DataStore"
            })
            .ToList();

        return Task.FromResult(Result<List<DataStoreTypeSummaryPayload>>.Succeeded(items));
    }
}
