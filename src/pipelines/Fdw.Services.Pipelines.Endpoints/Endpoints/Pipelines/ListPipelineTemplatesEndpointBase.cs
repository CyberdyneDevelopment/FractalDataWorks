using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Pagination;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Tags;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Lists the pipelines that are templates (FDW-3379), for the picker that makes a pipeline from one.
/// </summary>
/// <remarks>
/// It is the pipeline list, with one more question asked of each pipeline: whether it is a template. Its search and its <c>?tag=</c> are the list's own, read by the same
/// query (FDW-8857: the tag service is handed down as the list takes it, so a host that runs the Tags service answers <c>?tag=</c>, and one that does not refuses it). The question is asked of every pipeline
/// before the page is cut, so a page holds the templates from its skip on and is full unless it is the last; a caller that reads one page without following hasMore
/// still sees the first page of templates, wherever they stand among the pipelines.
/// <para>
/// The pipelines are read in batches of the size the paging settings give the caller (<see cref="PaginationQuery.ResolveBatchSize{TOwner}(Microsoft.AspNetCore.Http.HttpContext, ILogger{TOwner}, CancellationToken)"/>: the default page, cut at the largest
/// page), so nothing here fixes a size, and a setting that is missing fails the list. A pipeline whose own record cannot be read fails the list with that failure: a
/// shorter list would hide a template (FDW-8810).
/// </para>
/// </remarks>
public abstract class ListPipelineTemplatesEndpointBase : ListPipelinesEndpointBase
{
    private readonly PipelineServiceConfigurationProvider _provider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListPipelineTemplatesEndpointBase"/> class as 1.8.0 did, with no Tags service (FDW-8857): a derived endpoint compiled against 1.8.0 still binds
    /// it. A host that runs the Tags service uses the overload that takes it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    protected ListPipelineTemplatesEndpointBase(ILogger<ListPipelineTemplatesEndpointBase> logger, PipelineServiceConfigurationProvider provider)
        : this(logger, provider, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ListPipelineTemplatesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; <see langword="null"/> on a host that does not run it, which then refuses a request that sends <c>tag</c> (FDW-3816).</param>
    protected ListPipelineTemplatesEndpointBase(
        ILogger<ListPipelineTemplatesEndpointBase> logger, PipelineServiceConfigurationProvider provider, ITagService? tags) : base(logger, provider, tags)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string Route => "/pipelines/templates";

    /// <inheritdoc />
    protected override string EndpointSummary => "List pipeline templates";

    /// <inheritdoc />
    protected override string EndpointDescription => "Lists the pipelines that are templates: a new pipeline is made from one with From template.";

    /// <summary>Reads every page of the pipeline list, keeps the templates, and cuts the page asked for from them.</summary>
    /// <param name="paging">The page asked for.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page of templates, with the number of templates as its total; the failure of a read or of a missing paging setting.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DomainConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        var batch = await PaginationQuery.ResolveBatchSize(HttpContext, Logger, ct).ConfigureAwait(false);
        if (!batch.HasSucceeded(out var batchValue))
        {
            return batch.PassUp<ConfigurationPage<DomainConfiguration>>();
        }

        var templates = new List<DomainConfiguration>();
        for (var skip = 0; ; skip += batchValue)
        {
            var read = await ReadPipelines(new PaginatedListRequest { Skip = skip, Take = batchValue }, ct).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read;
            }

            await foreach (var item in readValue.Items.WithCancellation(ct).ConfigureAwait(false))
            {
                var template = await IsTemplate(item, ct).ConfigureAwait(false);
                if (!template.HasSucceeded(out var templateValue))
                {
                    return template.PassUp<ConfigurationPage<DomainConfiguration>>();
                }

                if (templateValue)
                {
                    templates.Add(item);
                }
            }

            if (!readValue.Outcome.IsSuccess)
            {
                return readValue.Outcome.PassUp<ConfigurationPage<DomainConfiguration>>();
            }

            if (!readValue.HasMore)
            {
                break;
            }
        }

        var page = templates.Skip(paging.Skip).Take(paging.Take).ToList();
        var hasMore = templates.Count > (long)paging.Skip + paging.Take;
        return Result<ConfigurationPage<DomainConfiguration>>.Succeeded(
            new ConfigurationPage<DomainConfiguration>(paging.Skip, paging.Take, hasMore, _ => page.ToAsyncEnumerable(), templates.Count));
    }

    /// <summary>Reads one batch of the pipeline list, its tag selection and search kept.</summary>
    /// <param name="batch">The batch to read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The batch, or the failure of its read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<ConfigurationPage<DomainConfiguration>>> ReadPipelines(PaginatedListRequest batch, CancellationToken ct)
        => base.LoadPage(batch, ct);

    /// <summary>Reads a pipeline's own record, without its components.</summary>
    /// <param name="name">The pipeline's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The record, or the failure of its read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<IPipelineImplementationConfiguration>> ReadRecord(string name, CancellationToken ct)
        => _provider.Get(name, ConfigurationLevels.RecordOnly, ct);

    /// <summary>Whether the pipeline is a template: its own record is read, without its components.</summary>
    /// <param name="item">The pipeline.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when the pipeline is named and is a template; the failure when its record cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async ValueTask<Result<bool>> IsTemplate(DomainConfiguration item, CancellationToken ct)
    {
        if (!await Include(item, ct).ConfigureAwait(false))
        {
            return Result<bool>.Succeeded(false);
        }

        var read = await ReadRecord(item.Name, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<bool>();
        }

        return Result<bool>.Succeeded(readValue is ITemplatePipelineConfiguration { IsTemplate: true });
    }
}
