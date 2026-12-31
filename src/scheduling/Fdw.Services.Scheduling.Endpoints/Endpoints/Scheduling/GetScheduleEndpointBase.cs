using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Generic base endpoint for retrieving a specific schedule configuration by name.
/// </summary>
/// <typeparam name="TConfig">The concrete schedule configuration type.</typeparam>
public abstract class GetScheduleEndpointBase<TConfig> : CrudGetEndpointBase<ScheduleNameRequest, ScheduleDetailDto>
    where TConfig : class, IScheduleImplementationConfiguration
{
    private readonly ScheduleConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="GetScheduleEndpointBase{TConfig}"/> class.</summary>
    protected GetScheduleEndpointBase(ILogger<GetScheduleEndpointBase<TConfig>> logger, ScheduleConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "schedules";

    /// <summary>Returns the schedule name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(ScheduleNameRequest request) => request.Name;

    /// <summary>Finds a schedule by name and maps it to a detail DTO.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ScheduleDetailDto?>> FindByIdentifier(ScheduleNameRequest request, CancellationToken ct)
    {
        var scheduleResult = await _provider.Get(request.Name, ct).ConfigureAwait(false);

        // A read that fails is passed up with its own code, never answered as not found (FDW-8360): a schedule nothing is attached under is refused with SERVICES-61006.
        if (!scheduleResult.HasSucceeded(out var schedule))
        {
            return scheduleResult.PassUp<ScheduleDetailDto?>();
        }

        ScheduleDetailDto? detail = schedule != null
            ? MapToDetail((TConfig)schedule) : null;
        return detail is null ? Result<ScheduleDetailDto?>.NoValue() : Result<ScheduleDetailDto?>.Succeeded(detail);
    }

    /// <summary>Maps a concrete schedule configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract ScheduleDetailDto MapToDetail(TConfig config);
}
