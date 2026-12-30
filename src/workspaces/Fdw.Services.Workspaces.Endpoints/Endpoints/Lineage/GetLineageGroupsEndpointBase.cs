using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Data;
using Fdw.Services.Tags;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Answers the groups of data sets and containers, and the lines pipelines draw between them, so a map can start above data-set level.</summary>
public abstract class GetLineageGroupsEndpointBase : LineageEndpointBase<LineageGroupsRequest, LineageGroupsResponse>
{
    private const string DataSetKind = "DataSet";
    private const string DataStoreKind = "DataStore";
    private static readonly Dictionary<Guid, IReadOnlyList<string>> NoTags = [];

    private readonly ITagService _tags;

    /// <summary>Initializes a new instance of the <see cref="GetLineageGroupsEndpointBase"/> class.</summary>
    protected GetLineageGroupsEndpointBase(
        ILogger<GetLineageGroupsEndpointBase> logger,
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        PipelineServiceConfigurationProvider pipelines,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IFrameworkAuthorizationService authorization,
        ITagService tags)
        : base(logger, dataSets, dataStores, pipelines, variations, categories, workspaces, access, authorization)
    {
        _tags = tags;
    }

    public override void Configure() => ConfigureLineage(
        "/lineage/groups",
        "Get the groups of data sets and the lines between them",
        "groupBy is required: category groups the data sets by category (the ones under none are Uncategorized), tag puts each data set in the group " +
        "of every tag it carries (the ones with none are Untagged), so the groups of a data set with several tags overlap. The containers pipelines read or " +
        "write directly are grouped by data store and path. A line goes from one group to another wherever a pipeline reads from the first and writes to the " +
        "second; it says how many pipelines run along it and names up to the LineageLinePipelines setting of them. A pipeline whose ends sit in one group draws no line, and ends that " +
        "share one tag draw no line for that tag. category limits a grouping by category to that category and the categories under it. tag limits a grouping " +
        "by tag to the data sets that carry it, grouped by their other tags. With groupBy=tag, containerGroups is required too: storePath keeps the containers " +
        "in their data store path groups, storeTags puts a container in the group of each tag its data store carries. Only what the caller can see is counted, as on the lineage and the map.");

    public override async Task HandleAsync(LineageGroupsRequest req, CancellationToken ct)
        => await Reply(await Group(req, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<LineageGroupsResponse>> Group(LineageGroupsRequest request, CancellationToken ct)
    {
        var ask = LineageRequests.Groups(request, LineageLogger);
        if (!ask.HasSucceeded(out var askValue)) return ask.PassUp<LineageGroupsResponse>();

        var limit = await LinePipelines(ct).ConfigureAwait(false);
        if (!limit.HasSucceeded(out var limitValue)) return limit.PassUp<LineageGroupsResponse>();

        var query = await Query(askValue!, limitValue, ct).ConfigureAwait(false);
        if (!query.HasSucceeded(out var queryValue)) return query.PassUp<LineageGroupsResponse>();

        var graph = await Reader.Read(
            request.Workspace, User, readCategories: string.Equals(askValue!.GroupBy, LineageGroups.ByCategory, StringComparison.Ordinal), ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue)) return graph.PassUp<LineageGroupsResponse>();

        var answer = LineageGroups.Of(graphValue!, queryValue!);
        WorkspaceLineageLog<LineageEndpointBase<LineageGroupsRequest, LineageGroupsResponse>>.GroupsBuilt(LineageLogger, askValue!.GroupBy, string.Concat(askValue!.Category, askValue!.Tag), answer.Groups.Count, answer.Lines.Count);
        return Result<LineageGroupsResponse>.Succeeded(answer);
    }

    // What the grouping is made from: the category's path for a category limit, or the tag of every data set (one read) for a tag grouping.
    // The number of pipelines a line names is the LineageLinePipelines setting for the caller's tenant; none is assumed, so an absent or non-positive one is refused.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> LinePipelines(CancellationToken ct)
    {
        var read = await Resolve<IEffectiveSettingsProvider>().Read<int>(SettingDefinitions.LineageLinePipelines, Resolve<ITenantContext>().TenantId, null, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? Result<int>.Succeeded(limit)
            : Failure.From(WorkspacesResultCodes.ByName("LineageSettingMissing"), LineageLogger, ResultDetails.Create("setting", SettingDefinitions.LineageLinePipelines));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<LineageGroupsQuery>> Query(LineageGroupsAsk ask, int maxPipelines, CancellationToken ct)
    {
        if (string.Equals(ask.GroupBy, LineageGroups.ByCategory, StringComparison.Ordinal))
        {
            var path = await Reader.CategoryPath(ask.Category, ct).ConfigureAwait(false);
            return !path.HasSucceeded(out var pathValue)
                ? path.PassUp<LineageGroupsQuery>()
                : Result<LineageGroupsQuery>.Succeeded(new LineageGroupsQuery(ask.GroupBy, pathValue, null, NoTags, false, NoTags, maxPipelines));
        }

        if (ask.Tag is not null)
        {
            var tag = await _tags.Get(ask.Tag, ct).ConfigureAwait(false);
            if (!tag.HasSucceeded(out _)) return tag.PassUp<LineageGroupsQuery>();
        }

        var tagged = await _tags.TagsByThing(DataSetKind, ct).ConfigureAwait(false);
        if (!tagged.HasSucceeded(out var taggedValue)) return tagged.PassUp<LineageGroupsQuery>();
        if (!ask.ContainersTakeStoreTags) return Result<LineageGroupsQuery>.Succeeded(new LineageGroupsQuery(ask.GroupBy, null, ask.Tag, taggedValue!, false, NoTags, maxPipelines));

        var stores = await _tags.TagsByThing(DataStoreKind, ct).ConfigureAwait(false);
        return !stores.HasSucceeded(out var storesValue)
            ? stores.PassUp<LineageGroupsQuery>()
            : Result<LineageGroupsQuery>.Succeeded(new LineageGroupsQuery(ask.GroupBy, null, ask.Tag, taggedValue!, true, storesValue!, maxPipelines));
    }
}
