using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Tags;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Base endpoint for listing configured pipelines, one page at a time (FDW-951).
/// Reads from <see cref="PipelineServiceConfigurationProvider"/> — the domain-owned gateway path
/// over pipe.Pipeline.
/// </summary>
/// <remarks>
/// A page is one read of the pipelines domain table: what a pipeline's summary shows -- its id, its name and
/// its kind, which is the domain row's implementation -- is all on the domain row, so no pipeline's
/// implementation or stages are read to list it (FDW-1003). The domain adds no field to its row.
/// <para>
/// <c>?q=</c> finds a pipeline by its name, its description and its parameters' descriptions in that one read (FDW-8145). The list shows no description, so it
/// reads none: a search can find a pipeline by one good part of a description whose parts are broken, and the read of that pipeline still fails.
/// </para>
/// </remarks>
public abstract class ListPipelinesEndpointBase : CrudPageEndpointBase<DomainConfiguration, PipelineSummaryResponse>
{
    private readonly PipelineServiceConfigurationProvider _configProvider;
    private readonly ITagService? _tags;

    /// <summary>Initializes a new instance of the <see cref="ListPipelinesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="configProvider">Reads the pipelines.</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; absent on a host that does not run it, which then refuses a request that sends <c>tag</c> (FDW-3816).</param>
    protected ListPipelinesEndpointBase(
        ILogger<ListPipelinesEndpointBase> logger,
        PipelineServiceConfigurationProvider configProvider,
        ITagService? tags = null) : base(logger)
    {
        _configProvider = configProvider;
        _tags = tags;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "pipelines";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override bool Scoped => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of pipelines in name order. ?q= finds text in the name, the description and the descriptions of the parameters, as far as the " +
        "DescriptionSearchReach setting reaches; ?tag= keeps the pipelines that carry every tag stated; ?organizationId= keeps the pipelines of one organization; " +
        "?app= keeps the pipelines in one app, by its name or slug; ?workspace= keeps the pipelines in one workspace, by its name; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    /// <remarks><c>?tag=</c> keeps the pipelines that carry every tag stated (FDW-3816), in the query that searches, pages and counts them (FDW-8145).</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var selection = await TagSelection.Read(TaggedWith, _tags, "Pipeline", Logger, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue) || selectionValue is null)
            return selection.PassUp<ConfigurationPage<DomainConfiguration>>();

        var kept = await Scope.Narrow(
            selectionValue.Narrow(Search.IdFilter(nameof(DomainConfiguration.Id)), nameof(DomainConfiguration.Id)), _configProvider.AppLinkKind, HttpContext.RequestServices, ct).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var keptValue))
            return kept.PassUp<ConfigurationPage<DomainConfiguration>>();

        return PlainRecords.Of(await _configProvider.Get(
            new DomainQuery(keptValue, null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search), ct).ConfigureAwait(false), ct);
    }

    /// <summary>Leaves out pipelines with no name.</summary>
    /// <param name="item">The pipeline.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True to list the pipeline.</returns>
    protected override ValueTask<bool> Include(DomainConfiguration item, CancellationToken ct)
        => ValueTask.FromResult(!string.IsNullOrWhiteSpace(item.Name));

    /// <summary>Maps a pipeline to its summary; a pipeline with no kind fails the page.</summary>
    /// <param name="item">The pipeline.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The summary, or the failure that ends the page.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<PipelineSummaryResponse>> ToSummary(DomainConfiguration item, CancellationToken ct)
        => Task.FromResult<Result<PipelineSummaryResponse>>(string.IsNullOrEmpty(item.Implementation)
            ? Failure.From(Logging.PipelineEndpointLog<CrudPageEndpointBase<DomainConfiguration, PipelineSummaryResponse>>.PipelineMissingKind(Logger, item.Name))
            : Result<PipelineSummaryResponse>.Succeeded(MapToSummary(item)));

    /// <summary>Maps a pipeline to its summary.</summary>
    /// <param name="config">The pipeline, as the pipelines domain table holds it.</param>
    /// <returns>The summary.</returns>
    protected virtual PipelineSummaryResponse MapToSummary(DomainConfiguration config)
    {
        return new PipelineSummaryResponse
        {
            Id = config.Id,
            Name = config.Name,
            PipelineType = config.Implementation!
        };
    }
}
