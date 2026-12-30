using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Finds data sets, data stores and pipelines by name, for picking the node a lineage view is centred on.</summary>
public abstract class SearchLineageEndpointBase : LineageEndpointBase<LineageSearchRequest, List<LineageSearchHitDto>>
{
    /// <summary>Initializes a new instance of the <see cref="SearchLineageEndpointBase"/> class.</summary>
    protected SearchLineageEndpointBase(
        ILogger<SearchLineageEndpointBase> logger,
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        PipelineServiceConfigurationProvider pipelines,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IFrameworkAuthorizationService authorization)
        : base(logger, dataSets, dataStores, pipelines, variations, categories, workspaces, access, authorization)
    {
    }

    public override void Configure() => ConfigureLineage(
        "/lineage/search",
        "Search lineage nodes by name",
        "Returns the data sets, data stores and pipelines whose names contain the text (or start with it, with match=startsWith), " +
        "ignoring case, the closest names first, at most the configured most (Workspaces:Default:LineageSearchMaxTake, 100 by default; LineageSearchDefaultTake, 20, when take is omitted). kinds names the kinds to search and defaults " +
        "to DataSet, DataStore and Pipeline. skip pages through the matches. Names are found in the domain tables, so a search never " +
        "reads the whole map. With paged=true the answer is the paged envelope and every hit carries the path that leads to it: the " +
        "workspace the search was scoped to, when it was scoped, then the hit. Hidden objects are absent.");

    public override async Task HandleAsync(LineageSearchRequest req, CancellationToken ct)
    {
        var found = await Find(req, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            await Reply(found.PassUp<List<LineageSearchHitDto>>(), ct).ConfigureAwait(false);
            return;
        }

        if (req.Paged != true)
        {
            await Reply(Hits(foundValue!), ct).ConfigureAwait(false);
            return;
        }

        await Send.ResultAsync(TypedResults.Json(LineageResponses.PagedHits(foundValue!))).ConfigureAwait(false);
    }

    [ReturnsResultCodes]
    private static Result<List<LineageSearchHitDto>> Hits(LineageSearchPage page)
        => Result<List<LineageSearchHitDto>>.Succeeded(LineageResponses.Hits(page.Items));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<LineageSearchPage>> Find(LineageSearchRequest request, CancellationToken ct)
    {
        var query = LineageRequests.Search(request, Resolve<WorkspaceLimits>(), LineageLogger);
        if (!query.HasSucceeded(out var queryValue)) return query.PassUp<LineageSearchPage>();

        var page = await Reader.Search(request.Workspace, queryValue!, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue)) return page;

        WorkspaceLineageLog<LineageEndpointBase<LineageSearchRequest, List<LineageSearchHitDto>>>.SearchAnswered(LineageLogger, queryValue!.Text, pageValue!.Items.Count);
        return page;
    }
}
