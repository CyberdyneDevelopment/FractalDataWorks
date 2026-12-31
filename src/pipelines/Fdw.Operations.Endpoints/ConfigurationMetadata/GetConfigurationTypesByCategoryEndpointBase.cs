using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.ConfigurationMetadata;

/// <summary>
/// Tier 2 default endpoint to list configuration types by category.
/// </summary>
/// <remarks>
/// Why: Wave C4 replaces ConfigurationTypes.GetByServiceCategory() with
/// IConfigurationContainerLookup.ByCategory(). Returns empty until Wave A6 adds
/// SectionPath metadata to IDataContainer.
/// </remarks>
public abstract class GetConfigurationTypesByCategoryEndpointBase : CrudListEndpointBase<GetTypesByCategoryRequest, ConfigurationTypeSummaryDto>
{
    private readonly IConfigurationContainerLookup _containerLookup;

/// <summary>Initializes a new instance of the endpoint.</summary>
    protected GetConfigurationTypesByCategoryEndpointBase(ILogger<GetConfigurationTypesByCategoryEndpointBase> logger, IConfigurationContainerLookup containerLookup) : base(logger)
    {
        _containerLookup = containerLookup;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "configuration-types";

    /// <summary>Gets the authorization policy for read access.</summary>
    protected override string ReadPolicy => "configurations:read";

    /// <summary>Gets the route template for this endpoint.</summary>
    protected override string Route => "/configuration/types";

    /// <summary>Gets the OpenAPI summary for this endpoint.</summary>
    protected override string EndpointSummary => "List configuration types by category";

    /// <summary>Gets the OpenAPI description for this endpoint.</summary>
    protected override string EndpointDescription =>
        "Returns all available configuration types for a given category (Connection, DataStore, etc.). " +
        "Types are discovered automatically via the ctrl IDataStore tree.";

    /// <summary>Loads configuration types filtered by the requested category.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<List<ConfigurationTypeSummaryDto>>> LoadItems(GetTypesByCategoryRequest request, CancellationToken ct)
        => Task.FromResult(MapTypes(request.Category));

    /// <summary>Maps containers in the specified category to summary DTOs.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Result<List<ConfigurationTypeSummaryDto>> MapTypes(string category)
    {
        var containers = _containerLookup.ByCategory(category);
        if (!containers.HasSucceeded(out var containersValue) || containersValue is null)
            return containers.PassUp<List<ConfigurationTypeSummaryDto>>();

        return Result<List<ConfigurationTypeSummaryDto>>.Succeeded(containersValue
            .Select(ConfigurationTypeMapper.ToSummary)
            .OrderBy(t => t.DisplayName, StringComparer.Ordinal)
            .ToList());
    }
}
