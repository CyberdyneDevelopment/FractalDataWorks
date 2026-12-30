using Fdw.Data.DataSets.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Reads one category by name (FDW-1465).</summary>
public abstract class GetCategoryEndpointBase : CrudGetEndpointBase<CategoryNameRequest, CategoryPayload>
{
    private readonly ICategoryConfigurationProvider _categories;

    /// <summary>Initializes a new instance of the <see cref="GetCategoryEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="categories">The categories.</param>
    protected GetCategoryEndpointBase(ILogger<GetCategoryEndpointBase> logger, ICategoryConfigurationProvider categories)
        : base(logger)
    {
        _categories = categories;
    }

    /// <inheritdoc />
    protected override string ResourceName => "categories";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(CategoryNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<CategoryPayload?>> FindByIdentifier(CategoryNameRequest request, CancellationToken ct) =>
        CategoryReads.Find(_categories, request.Name, Logger, ct);
}
