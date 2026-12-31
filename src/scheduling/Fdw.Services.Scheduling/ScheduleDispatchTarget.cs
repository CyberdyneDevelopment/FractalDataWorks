using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling;

/// <summary>
/// Gives the job client a schedule's fires are sent through: over the connection <see cref="IScheduleImplementationConfiguration.DispatchConnectionName"/>
/// names, or over the scheduler host's PipelineJobDispatch connection when the schedule names none.
/// </summary>
public sealed class ScheduleDispatchTarget : IScheduleDispatchTarget
{
    // The width of sched.ScheduleConfiguration.DispatchConnectionName.
    private const int ConnectionNameLength = 200;

    private readonly IPipelineJobClientProvider _clients;
    private readonly ILogger<ScheduleDispatchTarget> _logger;

    /// <summary>Initializes a new instance of the <see cref="ScheduleDispatchTarget"/> class.</summary>
    /// <param name="clients">Gives the job client over a named connection or over the host's default.</param>
    /// <param name="logger">The logger.</param>
    public ScheduleDispatchTarget(IPipelineJobClientProvider clients, ILogger<ScheduleDispatchTarget>? logger = null)
    {
        _clients = clients;
        _logger = logger ?? NullLogger<ScheduleDispatchTarget>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IPipelineJobClient>> Get(IScheduleImplementationConfiguration schedule, CancellationToken cancellationToken = default)
    {
        // Only a schedule that states none takes the host's default: a blank or over-long value is one the schedule states and cannot be used,
        // and sending its fires somewhere else would run them on a host nobody chose.
        if (schedule.DispatchConnectionName is null)
        {
            ScheduleDispatchLog<ScheduleDispatchTarget>.DefaultConnection(_logger, schedule.Name);
            return _clients.GetDefault(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(schedule.DispatchConnectionName) || schedule.DispatchConnectionName.Length > ConnectionNameLength)
        {
            return Task.FromResult<Result<IPipelineJobClient>>(Failure.From(
                ScheduleDispatchLog<ScheduleDispatchTarget>.ConnectionNameNotUsable(_logger, schedule.Name, ConnectionNameLength)));
        }

        ScheduleDispatchLog<ScheduleDispatchTarget>.NamedConnection(_logger, schedule.Name, schedule.DispatchConnectionName);
        return _clients.Get(schedule.DispatchConnectionName, cancellationToken);
    }
}
