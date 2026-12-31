using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.Models;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Lists the transformations (FDW-846): <c>GET /transformations</c>, one page at a time in name order (FDW-951).</summary>
/// <remarks>
/// Each transformation on the page is read whole: its payload carries its parameters, and each result of a Built transformation its value type. <c>?q=</c> finds a
/// transformation by its name and its description, in the one query that reads the page and each transformation's description (FDW-8146).
/// </remarks>
public abstract class ListTransformationsEndpointBase : CrudPageEndpointBase<ITransformationImplementationConfiguration, TransformationPayload>
{
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly TransformationKindContext _context;

    /// <summary>Initializes a new instance of the <see cref="ListTransformationsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformations">Reads the Transformation domain.</param>
    /// <param name="settings">Supplies the limits on a calculation, which typing a result needs.</param>
    protected ListTransformationsEndpointBase(ILogger<ListTransformationsEndpointBase> logger,
        ITransformationConfigurationProvider transformations, IEffectiveSettingsProvider settings) : base(logger)
    {
        _transformations = transformations;
        _context = new TransformationKindContext(settings, logger.ForOwner<TransformationKindContext>());
    }

    /// <inheritdoc/>
    protected override string ResourceName => "transformations";

    /// <inheritdoc/>
    protected override string ReadPolicy => "datasets:read";

    /// <inheritdoc/>
    protected override string EndpointSummary => "List transformations";

    /// <inheritdoc/>
    protected override string EndpointDescription =>
        "Streams one page of the transformations defined once and attachable to field mappings, standard (system-provided) and custom, in name order. ?q= finds text " +
        "in the name and in the description, as ?match= says and as far as the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?total=true adds how " +
        "many transformations the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc/>
    protected override bool Searchable => true;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<ITransformationImplementationConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        FieldMappingTransformationEndpointLog<CrudPageEndpointBase<ITransformationImplementationConfiguration, TransformationPayload>>.ListingTransformations(Logger);
        return _transformations.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<TransformationPayload>> ToSummary(ITransformationImplementationConfiguration item, CancellationToken ct)
        => TransformationEndpointSupport.ToSummary(item, _context, ct);
}
