using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Judges whether a caller may change a saved schedule without using rights they do not have (FDW-11056), and gives the run roles to record.
/// </summary>
/// <remarks>
/// <para>
/// What a schedule runs is its pipeline, its parameters and its run roles, each compared with the stored value, so an update that sends the stored values back changes
/// nothing. The grant's own person changes what their schedule runs without agreeing again. Anybody else states a grant of their own, or removes the grant and holds the
/// run roles. A pipeline or parameters changed, or a grant removed, with no roles stated, is judged on the stored roles as if the caller had stated them.
/// </para>
/// <para>
/// A grant the request states anew is judged where it is issued (<see cref="ScheduleRunAsGrants"/>). A removal does not read the grant, so a schedule whose grant
/// cannot be read can still be repaired.
/// </para>
/// </remarks>
internal sealed class ScheduleChangeRights
{
    private const string PipelineChange = "the pipeline";
    private const string ParametersChange = "the parameters";
    private const string RunRolesChange = "the run roles";
    private const string GrantRemoval = "the run-as grant";

    private readonly IRunGrants _grants;
    private readonly RunRoleAuthority _runRoles;

    public ScheduleChangeRights(IRunGrants grants, RunRoleAuthority runRoles)
    {
        _grants = grants;
        _runRoles = runRoles;
    }

    /// <summary>Judges the update against the stored schedule, before anything of it is applied.</summary>
    /// <returns>The run roles to record, or null when the request states none; or the refusal.</returns>
    public async Task<IGenericResult<IReadOnlyList<string>?>> Judge(
        IAuthenticationContext caller, UpdateScheduleRequest request, IScheduleImplementationConfiguration stored, ILogger logger, CancellationToken cancellationToken)
    {
        var changes = Changes(request, stored);
        if (request.RunAs is null && stored.RunGrantId is { } grantId && changes.Count > 0)
        {
            var own = await OwnGrant(caller, request.Name, grantId, Named(changes), logger, cancellationToken).ConfigureAwait(false);
            return own.IsFailure
                ? own.ToNewResult<IReadOnlyList<string>?>()
                : await Stated(caller, request, stored, changes, logger, cancellationToken).ConfigureAwait(false);
        }

        var recorded = await Stated(caller, request, stored, changes, logger, cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            return recorded;
        }

        var removes = request.RunAs is { Remove: true } && stored.RunGrantId is not null;
        var onStoredRoles = request.RunAs is not { Remove: false }
            && !changes.Contains(RunRolesChange, StringComparer.Ordinal)
            && (removes || changes.Count > 0);
        if (!onStoredRoles)
        {
            return recorded;
        }

        var held = await HoldsStoredRoles(caller, request.Name, stored, Named(removes ? [.. changes, GrantRemoval] : changes), logger, cancellationToken).ConfigureAwait(false);
        return held.IsFailure ? held.ToNewResult<IReadOnlyList<string>?>() : recorded;
    }

    private static string Named(List<string> changes) => string.Join(" and ", changes);

    private static List<string> Changes(UpdateScheduleRequest request, IScheduleImplementationConfiguration stored)
    {
        List<string> changes = [];
        if (request.PipelineId is { } pipelineId && pipelineId != stored.PipelineId)
        {
            changes.Add(PipelineChange);
        }

        if (request.Parameters is not null && !SameParameters(ScheduleParameterMapper.ToConfiguration(request.Parameters), stored.Parameters))
        {
            changes.Add(ParametersChange);
        }

        if (request.RunRoles is not null && !SameRoles(request.RunRoles, stored.RunRoleNames))
        {
            changes.Add(RunRolesChange);
        }

        return changes;
    }

    // A stored value of null is read back as empty (ScheduleParameterMapper.ToValues), so the two compare as the same.
    private static bool SameParameters(IDictionary<string, string?> stated, IDictionary<string, string?> stored) =>
        stated.Count == stored.Count
        && stored.All(parameter => stated.Any(other =>
            string.Equals(other.Key, parameter.Key, StringComparison.OrdinalIgnoreCase)
            && string.Equals(string.Concat(other.Value), string.Concat(parameter.Value), StringComparison.Ordinal)));

    private static bool SameRoles(IEnumerable<string> stated, IReadOnlyList<string> stored)
    {
        var chosen = RunRoleSelection.Chosen(stated);
        return chosen.Count > 0 && new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase).SetEquals(stored);
    }

    // Only the grant's own person changes what a schedule with a grant runs without stating a RunAs.
    private async Task<IGenericResult> OwnGrant(
        IAuthenticationContext caller, string scheduleName, Guid grantId, string changed, ILogger logger, CancellationToken cancellationToken)
    {
        var read = await _grants.Read(grantId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read;
        }

        // A read that answers no grant matches no person, so the change is refused.
        return RunPerson.Of(caller) is { } person && person == read.Value?.PersonId
            ? GenericResult.Success()
            : GenericResult.Failure(ScheduleEndpointLog.RunAsOfAnotherPerson(logger, scheduleName, changed));
    }

    // Roles the request states that differ from the stored ones replace them, and only with roles the caller holds (FDW-1161). Stated roles equal to the stored ones
    // change nothing, so the stored ones are recorded again without judging them as newly named.
    private async Task<IGenericResult<IReadOnlyList<string>?>> Stated(
        IAuthenticationContext caller, UpdateScheduleRequest request, IScheduleImplementationConfiguration stored, List<string> changes,
        ILogger logger, CancellationToken cancellationToken)
    {
        if (request.RunRoles is null)
        {
            return GenericResult<IReadOnlyList<string>?>.Success(null);
        }

        if (!changes.Contains(RunRolesChange, StringComparer.Ordinal))
        {
            return GenericResult<IReadOnlyList<string>?>.Success(stored.RunRoleNames);
        }

        var authorized = await _runRoles.Authorize(caller, stored.PipelineName, request.RunRoles, logger, cancellationToken).ConfigureAwait(false);
        return authorized.IsFailure
            ? authorized.ToNewResult<IReadOnlyList<string>?>()
            : GenericResult<IReadOnlyList<string>?>.Success(authorized.Value);
    }

    private async Task<IGenericResult> HoldsStoredRoles(
        IAuthenticationContext caller, string scheduleName, IScheduleImplementationConfiguration stored, string changed, ILogger logger, CancellationToken cancellationToken)
    {
        if (RunRoleSelection.Refusal(caller, RunRoleSelection.Chosen(stored.RunRoleNames)) is { } reason)
        {
            return GenericResult.Failure(ScheduleEndpointLog.StoredRunRolesNotHeld(logger, scheduleName, changed, reason));
        }

        return await _runRoles.Authorize(caller, stored.PipelineName, stored.RunRoleNames, logger, cancellationToken).ConfigureAwait(false);
    }
}
