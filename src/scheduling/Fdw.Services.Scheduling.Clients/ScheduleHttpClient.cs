using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Clients;

/// <summary>
/// HTTP client implementation for the scheduling service.
/// </summary>
public class ScheduleHttpClient : ApiClientBase, IScheduleClient, IResourceQueryClient<ScheduleInfoDto, ScheduleInfoDto>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleHttpClient"/> class.
    /// </summary>
    public ScheduleHttpClient(HttpClient httpClient, ILogger<ScheduleHttpClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<ScheduleTypeSummary>>> GetScheduleTypes(CancellationToken cancellationToken = default)
        => GetList<ScheduleTypeSummary>("schedules/types", cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<ScheduleInfoDto>>> List(CancellationToken cancellationToken = default)
    {
        return GetList<ScheduleInfoDto>("schedules", cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<ScheduleInfoDto>>> List(IReadOnlyList<string> tags, CancellationToken cancellationToken = default)
    {
        return GetList<ScheduleInfoDto>(WithRepeatedQuery("schedules", "tag", tags), cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ScheduleInfoDto>> Get(string name, CancellationToken cancellationToken = default)
    {
        return Get<ScheduleInfoDto>($"schedules/{name}", cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<CreateScheduleClientResponse>> CreateSchedule(
        CreateScheduleClientRequest request, CancellationToken cancellationToken = default)
    {
        return Post<CreateScheduleClientRequest, CreateScheduleClientResponse>("schedules", request, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> UpdateSchedule(
        string name, UpdateScheduleClientRequest request, CancellationToken cancellationToken = default)
    {
        return Patch<UpdateScheduleClientRequest>($"schedules/{name}", request, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> DeleteSchedule(string name, CancellationToken cancellationToken = default)
    {
        return Delete($"schedules/{name}", cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ScheduleInfoDto>> ToggleSchedule(string name, CancellationToken cancellationToken = default)
    {
        return Post<object, ScheduleInfoDto>($"schedules/{name}/toggle", new { }, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> FireSchedule(string name, CancellationToken cancellationToken = default)
    {
        return Post($"schedules/{name}/fire", cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ScheduleEventAnswer>> RaiseScheduleEvent(string eventName, CancellationToken cancellationToken = default)
    {
        return PostWithResponse<ScheduleEventAnswer>($"schedules/events/{Uri.EscapeDataString(eventName)}", cancellationToken);
    }
}
