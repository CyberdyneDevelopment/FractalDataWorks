using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Rights;

/// <summary>
/// Refuses a save or delete that changes what runs under a schedule or webhook whose rights the caller does not have (FDW-11040).
/// </summary>
public sealed class RunContentSaveGate : IRunContentSaveGate
{
    private static readonly string[] RequiredHolders = [RunRightsHolderKinds.Schedule, RunRightsHolderKinds.Webhook];

    private readonly IServiceScopeFactory _scopes;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly TimeProvider _time;
    private readonly ILogger<RunContentSaveGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="RunContentSaveGate"/> class.</summary>
    /// <param name="scopes">Opens the scope the holders and closures are read in.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="time">The clock a grant's end is judged by.</param>
    /// <param name="logger">The logger.</param>
    public RunContentSaveGate(
        IServiceScopeFactory scopes, IAuthenticationContextAccessor authentication, TimeProvider time, ILogger<RunContentSaveGate>? logger = null)
    {
        _scopes = scopes;
        _authentication = authentication;
        _time = time;
        _logger = logger ?? NullLogger<RunContentSaveGate>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Admits(RunContentChange change, CancellationToken cancellationToken = default)
    {
        var subject = change.After is { } written ? written : change.Before!;
        var pipeline = string.Equals(change.Kind, RunContentKinds.Pipeline, StringComparison.Ordinal);

        // A transformation is found by Id, so one being made is in no closure.
        if (change.Before is null && !pipeline) return Result.Succeeded();

        using var scope = _scopes.CreateScope();
        var renamed = IsRenamed(change);
        if (!renamed)
        {
            var differs = Differs(scope.ServiceProvider.GetRequiredService<IPipelineContentForm>(), change.Before!, change.After!);
            if (!differs.HasSucceeded(out var differsValue)) return differs.PassUp();
            if (!differsValue) return Result.Succeeded();
        }

        // Read before any scope of the system replaces the caller.
        var caller = _authentication.Current;
        // Everything the judgment reads comes from the store: a holder, a step or a grant another host just wrote counts.
        using var uncached = UncachedConfigurationReads.Begin();
        var found = await Blocking(scope.ServiceProvider, change, subject.Name, CalledBy(change, renamed && pipeline), caller, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var blocking) || blocking is null) return found.PassUp();

        RunContentSaveLog<RunContentSaveGate>.Judged(_logger, change.Kind, subject.Name, blocking.Count);
        return blocking.Count == 0 ? Result.Succeeded() : Refused(change.Kind, subject.Name, blocking, caller?.ActiveTenantId);
    }

    // Made, deleted or renamed.
    private static bool IsRenamed(RunContentChange change)
        => change.Before is null || change.After is null || !string.Equals(change.Before.Name, change.After.Name, StringComparison.OrdinalIgnoreCase);

    // The names a step may call that this change takes or gives up.
    private static List<string> CalledBy(RunContentChange change, bool byName)
        => byName ? [.. new[] { change.Before?.Name, change.After?.Name }.OfType<string>()] : [];

    // What the caller may see is named; a holder of another tenant is a reference and nothing else.
    [ReturnsResultCodes(100020)]
    private Result Refused(string kind, string name, List<RunRightsHolder> blocking, Guid? tenantId)
    {
        var visible = blocking.Where(holder => holder.TenantId == tenantId).ToList();
        var hidden = blocking.Where(holder => holder.TenantId != tenantId).ToList();
        return Failure.From(RunContentSaveLog<RunContentSaveGate>.UsesAnotherPersonsRights(
            _logger, kind, name,
            string.Join(", ", visible.Select(holder => $"{holder.Kind} '{holder.Name}'")),
            hidden.Count,
            string.Join(", ", hidden.Select(holder => $"{holder.Kind}:{holder.Id.ToString("D", CultureInfo.InvariantCulture)}"))));
    }

    // Whether the save changes what a run does.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<bool> Differs(IPipelineContentForm form, IImplementationConfiguration before, IImplementationConfiguration after)
    {
        var was = form.Fingerprint(before);
        if (!was.HasSucceeded(out var wasValue)) return was.PassUp<bool>();
        var becomes = form.Fingerprint(after);
        return !becomes.HasSucceeded(out var becomesValue)
            ? becomes.PassUp<bool>()
            : Result<bool>.Succeeded(!string.Equals(wasValue, becomesValue, StringComparison.Ordinal));
    }

    // The holders whose rights the changed content would run with.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<RunRightsHolder>>> Blocking(
        IServiceProvider services, RunContentChange change, string name, List<string> names, IAuthenticationContext? caller,
        CancellationToken cancellationToken)
    {
        var contributors = services.GetServices<IRunRightsHolders>().ToList();
        foreach (var required in RequiredHolders)
        {
            if (!contributors.Exists(contributor => string.Equals(contributor.Kind, required, StringComparison.Ordinal)))
                return Failure.From(RunContentSaveLog<RunContentSaveGate>.ContributorMissing(_logger, change.Kind, name, required));
        }

        List<RunRightsHolder> blocking = [];
        foreach (var contributor in contributors)
        {
            var read = await contributor.Holders(cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var holders) || holders is null) return NotRead(read.PassUp(), change.Kind, name).PassUp<List<RunRightsHolder>>();

            foreach (var holder in holders)
            {
                var stands = await StandsAgainst(services, holder, caller, cancellationToken).ConfigureAwait(false);
                if (!stands.HasSucceeded(out var standsValue)) return NotRead(stands.PassUp(), change.Kind, name).PassUp<List<RunRightsHolder>>();
                if (!standsValue) continue;

                var runs = await Runs(services, holder, change, names, cancellationToken).ConfigureAwait(false);
                if (!runs.HasSucceeded(out var runsValue)) return NotRead(runs.PassUp(), change.Kind, name).PassUp<List<RunRightsHolder>>();
                if (runsValue) blocking.Add(holder);
            }
        }

        return Result<List<RunRightsHolder>>.Succeeded(blocking);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result NotRead(Result failure, string kind, string name)
    {
        if (!failure.IsFailure) return failure;

        var reason = string.Empty;
        failure.LogAndEnd(message =>
        {
            reason = message.Message;
            return message;
        });
        return Failure.From(RunContentSaveLog<RunContentSaveGate>.HoldersNotRead(_logger, kind, name, reason));
    }

    // Whether the holder carries rights the caller does not have: a live grant of another person, or a stored run role the caller does not hold.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> StandsAgainst(
        IServiceProvider services, RunRightsHolder holder, IAuthenticationContext? caller, CancellationToken cancellationToken)
    {
        if (holder.RunGrantId is { } grantId)
        {
            Result<RunGrant> read;
            using (new SystemAuthenticationContextScope(_authentication))
            {
                read = await services.GetRequiredService<IRunGrants>().Read(grantId, cancellationToken).ConfigureAwait(false);
            }

            if (!read.HasSucceeded(out var grant) || grant is null) return read.PassUp<bool>();
            if (!grant.HasEnded(_time.GetUtcNow())
                && !(caller is not null && Guid.TryParse(caller.UserId, out var person) && person == grant.PersonId))
                return Result<bool>.Succeeded(true);
        }

        if (holder.RunRoles.Count == 0) return Result<bool>.Succeeded(false);

        // Roles the caller holds in another tenant do not count.
        if (caller is null || caller.ActiveTenantId != holder.TenantId) return Result<bool>.Succeeded(true);

        var authorized = await new RunRoleAuthority(services.GetRequiredService<IRoleGrants>())
            .Authorize(caller, holder.Name, holder.RunRoles, _logger, cancellationToken).ConfigureAwait(false);
        if (authorized.IsCancelled) return authorized.PassUp<bool>();
        if (authorized.IsSuccess) return Result<bool>.Succeeded(false);

        // A role the caller does not hold, or could not be shown to hold, stands against the save.
        authorized.LogAndEnd(reason => RunContentSaveLog<RunContentSaveGate>.RolesNotHeld(_logger, holder.Kind, holder.Name, reason.Message));
        return Result<bool>.Succeeded(true);
    }

    // Whether what the holder starts runs the changed content, read in the holder's tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Runs(
        IServiceProvider services, RunRightsHolder holder, RunContentChange change, List<string> names, CancellationToken cancellationToken)
    {
        var closure = await RunRightsHolderClosure.Of(services, _authentication, holder, cancellationToken).ConfigureAwait(false);
        return !closure.HasSucceeded(out var closureValue) || closureValue is null
            ? closure.PassUp<bool>()
            : Result<bool>.Succeeded(
                closureValue.Content.Any(entry => string.Equals(entry.Kind, change.Kind, StringComparison.Ordinal) && entry.Id == change.Id)
                || names.Any(name => closureValue.CalledNames.Contains(name, StringComparer.OrdinalIgnoreCase)));
    }
}
