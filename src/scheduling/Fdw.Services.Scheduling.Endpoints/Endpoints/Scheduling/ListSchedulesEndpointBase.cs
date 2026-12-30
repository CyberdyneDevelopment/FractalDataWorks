using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints.Logging;
using Fdw.Services.Tags;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Pagination;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Generic base endpoint for listing all configured schedules with pagination and filtering.
/// Uses the base <see cref="IScheduleImplementationConfiguration"/> type, which covers all schedule types.
/// </summary>
public abstract class ListSchedulesEndpointBase : CrudListEndpointBase<ListSchedulesRequest, ScheduleSummaryDto>
{
    private readonly IScheduleConfigurationProvider _provider;
    private readonly ITagService? _tags;

    /// <summary>Initializes a new instance of the <see cref="ListSchedulesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">Reads the schedules.</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; absent on a host that does not run it, which then refuses a request that sends <c>tag</c> (FDW-3816).</param>
    protected ListSchedulesEndpointBase(
        ILogger<ListSchedulesEndpointBase> logger,
        IScheduleConfigurationProvider provider,
        ITagService? tags = null) : base(logger)
    {
        _provider = provider;
        _tags = tags;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "schedules";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the schedules, filtered, sorted and paged. ?q= finds text in the name and the description, as far as the DescriptionSearchReach setting " +
        "reaches, in the one query that reads the schedules; ?match= says how the text is compared; ?id= keeps those ids. The list shows no description.";

    /// <summary>Loads all schedule configurations and maps them to summary DTOs.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<ScheduleSummaryDto>>> LoadItems(ListSchedulesRequest request, CancellationToken ct)
    {
        // Every schedule the search selects, read as deep as the summary needs (ScheduleDtoMapper.ReadLevels): a row shows its run parameters and run
        // roles, which are child collections, and a collection below the depth read comes back empty, not absent (FDW-1168). The search is in the one
        // query that reads them (FDW-8147); no description is read, as the list shows none. The filters and sort run on implementation columns the
        // query cannot filter on, so this list is filtered and paged here rather than by the provider (FDW-951).
        var allResult = await _provider.ReadEvery(
            Search.Ids, Search.Search, ScheduleDtoMapper.ReadLevels, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!allResult.HasSucceeded(out var all) || all is null)
        {
            return allResult.PassUp<List<ScheduleSummaryDto>>();
        }

        var selection = await TagSelection.Read(TaggedWith, _tags, "Schedule", Logger, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue) || selectionValue is null)
        {
            return selection.PassUp<List<ScheduleSummaryDto>>();
        }

        // ?tag= keeps the schedules that carry every tag named (FDW-3816).
        var tagged = selectionValue;
        var allSchedules = all
            .Where(config => !string.IsNullOrWhiteSpace(config.Name) && tagged.Keeps(config.Id))
            .ToList();

        var filtered = ApplyFilters(allSchedules, request);
        var sorted = ApplySort(filtered, request);
        if (!sorted.HasSucceeded(out var sortedValue) || sortedValue is null)
        {
            return sorted.PassUp<List<ScheduleSummaryDto>>();
        }

        var items = sortedValue
            .Select(MapToSummary)
            .ToList();

        // The schedules the read answered without travel on, and the list answer states them (FDW-8360).
        return Result<List<ScheduleSummaryDto>>.Succeeded(items, [.. allResult.Messages]);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Why Page/PageSize rather than skip/take: they are the fields <see cref="ListSchedulesRequest"/>
    /// declares, so they are the ones a caller reading the contract sends. They were bound and logged
    /// but never applied, so every call returned every schedule.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<PaginatedListRequest>> ResolvePaging(ListSchedulesRequest request, CancellationToken cancellationToken = default)
        => PaginationQuery.ResolvePage(HttpContext, Logger, request.Page, request.PageSize, cancellationToken);

    /// <summary>Applies filters from the request to the schedule list.</summary>
    protected virtual IReadOnlyList<IScheduleImplementationConfiguration> ApplyFilters(IReadOnlyList<IScheduleImplementationConfiguration> schedules, ListSchedulesRequest request)
    {
        var filtered = schedules.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(request.PipelineName))
        {
            filtered = filtered.Where(s => string.Equals(s.PipelineName, request.PipelineName, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(request.SchedulerType))
        {
            filtered = filtered.Where(s => string.Equals(s.ScheduleType, request.SchedulerType, StringComparison.OrdinalIgnoreCase));
        }

        if (request.IsEnabled.HasValue)
        {
            filtered = filtered.Where(s => s.IsEnabled == request.IsEnabled.Value);
        }

        return filtered.ToList();
    }

    /// <summary>Applies sorting from the request to the schedule list.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Result<IEnumerable<IScheduleImplementationConfiguration>> ApplySort(IReadOnlyList<IScheduleImplementationConfiguration> schedules, ListSchedulesRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SortBy))
        {
            return Result<IEnumerable<IScheduleImplementationConfiguration>>.Succeeded(schedules.OrderBy(s => s.Name, StringComparer.Ordinal));
        }

        var field = ScheduleSortFields.ByKey(request.SortBy.ToLowerInvariant());
        if (ReferenceEquals(field, ScheduleSortFields.NotFound))
        {
            return Failure.From(ScheduleEndpointLog<CrudListEndpointBase<ListSchedulesRequest, ScheduleSummaryDto>>.UnknownSortField(Logger, request.SortBy));
        }

        return Result<IEnumerable<IScheduleImplementationConfiguration>>.Succeeded(field.Order(schedules, request.SortDescending));
    }

    /// <summary>Maps a single schedule configuration to a summary DTO.</summary>
    protected virtual ScheduleSummaryDto MapToSummary(IScheduleImplementationConfiguration config) => ScheduleDtoMapper.Summary(config);
}
