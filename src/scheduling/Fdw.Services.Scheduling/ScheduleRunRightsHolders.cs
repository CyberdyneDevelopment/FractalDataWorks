using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Rights;

namespace Fdw.Services.Scheduling;

/// <summary>The schedules that carry a grant or run roles (FDW-11040).</summary>
public sealed class ScheduleRunRightsHolders : IRunRightsHolders
{
    private const string Domain = "Schedule";

    private readonly ScheduleConfigurationProvider _schedules;
    private readonly IAuthenticationContextAccessor _authentication;

    /// <summary>Initializes a new instance of the <see cref="ScheduleRunRightsHolders"/> class.</summary>
    /// <param name="schedules">Reads the schedules.</param>
    /// <param name="authentication">The caller.</param>
    public ScheduleRunRightsHolders(ScheduleConfigurationProvider schedules, IAuthenticationContextAccessor authentication)
    {
        _schedules = schedules;
        _authentication = authentication;
    }

    /// <inheritdoc />
    public string Kind => RunRightsHolderKinds.Schedule;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<RunRightsHolder>>> Holders(CancellationToken cancellationToken = default)
    {
        // Read as the system: a holder of another tenant counts too. Read from the store: one that another host just made counts too.
        using (UncachedConfigurationReads.Begin())
        using (new SystemAuthenticationContextScope(_authentication))
        {
            // Without filled members: no description is used, and a system context has no language of its own to read one in.
            var read = await _schedules.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (read.IsNone) return Result<IReadOnlyList<RunRightsHolder>>.Succeeded([]);
            return read.HasSucceeded(out var schedules) && schedules is not null
                ? Result<IReadOnlyList<RunRightsHolder>>.Succeeded([.. schedules
                    .Where(schedule => schedule.RunGrantId is not null || schedule.RunRoleNames.Count > 0)
                    .Select(schedule => new RunRightsHolder(
                        Kind, schedule.Id, schedule.TenantId, schedule.Name, schedule.PipelineId, schedule.RunGrantId, schedule.RunRoleNames))])
                : read.PassUp<IReadOnlyList<RunRightsHolder>>();
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveRights(RunRightsHolder holder, CancellationToken cancellationToken = default)
    {
        using var scope = holder.TenantId is { } tenantId
            ? new SystemAuthenticationContextScope(_authentication, tenantId)
            : new SystemAuthenticationContextScope(_authentication);

        var read = await _schedules.Get(holder.Id, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var schedule) || schedule is null) return read.PassUp();

        schedule.ReplaceRunRoles([]);
        schedule.ChangeEnabled(false);
        return await _schedules.Update(schedule, Domain, schedule.Implementation, schedule.Name, cancellationToken).ConfigureAwait(false);
    }
}
