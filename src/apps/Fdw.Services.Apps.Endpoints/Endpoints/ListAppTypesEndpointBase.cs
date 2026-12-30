using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the platform's app types with the services each offers: <c>GET /app-types</c> (FDW-9994).</summary>
public abstract class ListAppTypesEndpointBase : CrudListEndpointBase<AppTypeResponse>
{
    /// <summary>Initializes a new instance of the <see cref="ListAppTypesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    protected ListAppTypesEndpointBase(ILogger<ListAppTypesEndpointBase> logger)
        : base(logger)
    {
    }

    /// <inheritdoc />
    protected override string ResourceName => "app-types";

    /// <inheritdoc />
    protected override string ReadPolicy => "apps:read";

    /// <inheritdoc />
    protected override string EndpointSummary => "List the app types";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns each type of app the platform has, with the services an app of that type can be made of.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<List<AppTypeResponse>>> LoadItems(CancellationToken ct)
        => Task.FromResult(Result<List<AppTypeResponse>>.Succeeded(
            [.. AppTypes.All().Select(pair => new AppTypeResponse
            {
                Name = pair.Value.Name, DisplayName = pair.Value.DisplayName, Description = pair.Value.Description, Services = pair.Value.OfferedServices,
            })]));
}
