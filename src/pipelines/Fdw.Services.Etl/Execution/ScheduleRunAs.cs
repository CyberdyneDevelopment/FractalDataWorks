using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Says who a schedule's fire acts as (FDW-6144): it reads the schedule's row (the tenant's row-level security filters it), checks that the fire is for the pipeline and tenant the schedule has, reads
/// the grant the schedule stores, and refuses a grant that has ended, a grant that allows less than the run's roles carry, and a person who may no longer act. The person is judged by the judgment
/// a run that starts uses (<c>PipelineRunPerson.Judge</c>), so a person is never judged by two rules.
/// </summary>
public sealed class ScheduleRunAs : IScheduleRunAs
{
    private const string PathName = "sched";
    private const string ContainerName = "ScheduleConfiguration";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IRunGrants _grants;
    private readonly IServiceProvider _services;
    private readonly TimeProvider _time;
    private readonly ILogger<ScheduleRunAs> _logger;

    /// <summary>Initializes a new instance of the <see cref="ScheduleRunAs"/> class.</summary>
    /// <param name="gateways">Gives the platform's configuration gateway.</param>
    /// <param name="grants">Reads the schedule's grant.</param>
    /// <param name="services">The services the person is judged with: the eligibility check, the tenant provider, the person's permissions and the role grants.</param>
    /// <param name="time">The clock the grant's end is judged against.</param>
    /// <param name="logger">The logger.</param>
    public ScheduleRunAs(IConfigurationGatewayProvider gateways, IRunGrants grants, IServiceProvider services, TimeProvider time, ILogger<ScheduleRunAs>? logger = null)
    {
        _gateways = gateways;
        _grants = grants;
        _services = services;
        _time = time;
        _logger = logger ?? NullLogger<ScheduleRunAs>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ScheduledRunPerson>> Resolve(ScheduledFire fire, CancellationToken cancellationToken = default)
    {
        var read = await ReadSchedule(fire, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } schedule)
        {
            return read.PassUp<ScheduledRunPerson>();
        }

        if (schedule.PipelineId != fire.PipelineId || schedule.TenantId != fire.TenantId)
        {
            return Failure.From(ScheduleRunAsLog<ScheduleRunAs>.ScheduleGrantMismatch(
                _logger, fire.ScheduleId, fire.ExecutionId, schedule.PipelineId, schedule.TenantId, fire.PipelineName, fire.TenantId));
        }

        // Why a schedule with no grant is no refusal: its runs act as its tenant, as every schedule's always have, and no person is named.
        if (schedule.RunGrantId is not { } grantId)
        {
            return Result<ScheduledRunPerson>.Succeeded(new ScheduledRunPerson(null));
        }

        return await Judge(fire, grantId, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ScheduledRunPerson>> Judge(ScheduledFire fire, Guid grantId, CancellationToken cancellationToken)
    {
        // Why one refusal for a grant that is not there and one that could not be read: the grant service's own message says which, and the schedule's fire is refused either way.
        var refusals = new RunGrantRefusals(
            reason => ScheduleRunAsLog<ScheduleRunAs>.ScheduleGrantNotRead(_logger, fire.ScheduleId, grantId, fire.ExecutionId, reason),
            ended => ScheduleRunAsLog<ScheduleRunAs>.ScheduleGrantExpired(_logger, fire.ScheduleId, grantId, fire.ExecutionId, ended),
            notAllowed => ScheduleRunAsLog<ScheduleRunAs>.ScheduleGrantNotCovering(_logger, fire.ScheduleId, grantId, fire.ExecutionId, notAllowed));
        var judged = await RunGrantJudgment.Judge(
            _grants, _services, _time, grantId, new RunPersonSubject(fire.ExecutionId, fire.PipelineName, fire.RunRoles), fire.TenantId, refusals, _logger, cancellationToken)
            .ConfigureAwait(false);
        if (!judged.HasSucceeded(out var person))
        {
            return judged.PassUp<ScheduledRunPerson>();
        }

        ScheduleRunAsLog<ScheduleRunAs>.ActsAsPerson(_logger, fire.ScheduleId, fire.PipelineName, fire.ExecutionId, person, grantId);
        return Result<ScheduledRunPerson>.Succeeded(new ScheduledRunPerson(person));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ScheduleGrantLinkRecord>> ReadSchedule(ScheduledFire fire, CancellationToken cancellationToken)
    {
        var rows = await Gateway().Execute<IEnumerable<ScheduleGrantLinkRecord>>(
            Query.From<ScheduleGrantLinkRecord>(PlatformConnection.Name, PathName, ContainerName).Where("Id", fire.ScheduleId).Where("IsCurrent", true).Where("IsDeleted", false).Build(), cancellationToken)
            .ConfigureAwait(false);
        if (rows.IsCancelled)
        {
            return rows.PassUp<ScheduleGrantLinkRecord>();
        }

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.Caused(ScheduleRunAsLog<ScheduleRunAs>.ScheduleNotRead(_logger, fire.ScheduleId, fire.ExecutionId, rows.CurrentMessage)).PassUp<ScheduleGrantLinkRecord>();
        }

        return rowsValue.FirstOrDefault() is { } schedule
            ? Result<ScheduleGrantLinkRecord>.Succeeded(schedule)
            : Failure.From(ScheduleRunAsLog<ScheduleRunAs>.ScheduleNotFound(_logger, fire.ScheduleId, fire.PipelineName, fire.ExecutionId));
    }

    private IDataGateway Gateway()
    {
        var found = _gateways.Get(PlatformConnection.Name);
        return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
            ? gateway
            : throw new InvalidOperationException($"No configuration gateway is available for '{PlatformConnection.Name}'; it must be declared in the host's configurationSchema.json, with the table {PathName}.{ContainerName}.", new UnsuccessfulResultException(found.PassUp()));
    }
}
