using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Rights;

/// <summary>Takes the stored rights off a schedule or webhook for a manager of what it runs.</summary>
public sealed class RunRightsRemoval : IRunRightsRemoval
{
    private readonly IServiceProvider _services;
    private readonly IPipelineChangeRight _changeRight;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<RunRightsRemoval> _logger;

    /// <summary>Initializes a new instance of the <see cref="RunRightsRemoval"/> class.</summary>
    /// <param name="services">The scope's services: the holder readers, the closures and the grants.</param>
    /// <param name="changeRight">Judges who manages what a holder runs.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="logger">The logger.</param>
    public RunRightsRemoval(
        IServiceProvider services, IPipelineChangeRight changeRight, IAuthenticationContextAccessor authentication,
        ILogger<RunRightsRemoval>? logger = null)
    {
        _services = services;
        _changeRight = changeRight;
        _authentication = authentication;
        _logger = logger ?? NullLogger<RunRightsRemoval>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(string holderKind, Guid holderId, CancellationToken cancellationToken = default)
    {
        // Read before any scope of the system replaces the caller.
        var caller = _authentication.Current;
        var contributor = _services.GetServices<IRunRightsHolders>()
            .FirstOrDefault(candidate => string.Equals(candidate.Kind, holderKind, StringComparison.OrdinalIgnoreCase));
        if (caller is null || contributor is null)
            return Failure.From(RunRightsRemovalLog<RunRightsRemoval>.NotFound(_logger, holderKind, holderId));

        var read = await contributor.Holders(cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var holders) || holders is null) return read.PassUp();
        if (holders.FirstOrDefault(candidate => candidate.Id == holderId) is not { } holder)
            return Failure.From(RunRightsRemovalLog<RunRightsRemoval>.NotFound(_logger, holderKind, holderId));

        var manages = await Manages(holder, cancellationToken).ConfigureAwait(false);
        if (!manages.HasSucceeded(out var may)) return manages.PassUp();

        // A holder of another tenant is not told apart from one that is not there.
        if (!may)
        {
            return holder.TenantId == caller.ActiveTenantId
                ? Failure.From(RunRightsRemovalLog<RunRightsRemoval>.NotPermitted(_logger, holder.Kind, holder.Id))
                : Failure.From(RunRightsRemovalLog<RunRightsRemoval>.NotFound(_logger, holderKind, holderId));
        }

        var removed = await TakeRights(contributor, holder, caller.UserId, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess) return removed;

        RunRightsRemovalLog<RunRightsRemoval>.Removed(
            _logger, caller.UserId, holder.Kind, holder.Name, holder.Id, Text(holder.TenantId), string.Join(", ", holder.RunRoles), Text(holder.RunGrantId));
        return Result.Succeeded();
    }

    private static string Text(Guid? id) => id is { } value ? value.ToString("D", CultureInfo.InvariantCulture) : string.Empty;

    // Whether the caller manages a workspace that owns the holder's pipeline or anything its run uses.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> Manages(RunRightsHolder holder, CancellationToken cancellationToken)
    {
        var closure = await RunRightsHolderClosure.Of(_services, _authentication, holder, cancellationToken).ConfigureAwait(false);
        if (!closure.HasSucceeded(out var closureValue) || closureValue is null) return closure.PassUp<bool>();

        List<(string Kind, Guid Id)> run =
        [
            (RunContentKinds.Pipeline, holder.PipelineId),
            .. closureValue.Content.Select(entry => (entry.Kind, entry.Id)),
        ];
        foreach (var (kind, id) in run.Distinct())
        {
            var manages = await _changeRight.ManagesOwnerOf(kind, id, cancellationToken).ConfigureAwait(false);
            if (!manages.HasSucceeded(out var may)) return manages;
            if (may) return manages;
        }

        return Result<bool>.Succeeded(false);
    }

    // Switched off first: a failed revoke leaves a holder that does not run and can be removed again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TakeRights(IRunRightsHolders contributor, RunRightsHolder holder, string userId, CancellationToken cancellationToken)
    {
        var written = await contributor.RemoveRights(holder, cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess) return Partial(written, holder, userId, switchedOff: false);
        if (holder.RunGrantId is not { } grantId) return written;

        using var tenant = holder.TenantId is { } id
            ? new SystemAuthenticationContextScope(_authentication, id)
            : new SystemAuthenticationContextScope(_authentication);
        var revoked = await _services.GetRequiredService<IRunGrants>().Revoke(grantId, cancellationToken).ConfigureAwait(false);
        return revoked.IsSuccess ? revoked : Partial(revoked, holder, userId, switchedOff: true);
    }

    // The log says how far a failed removal got; the failure itself goes to the caller.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(failure))]
    private Result Partial(Result failure, RunRightsHolder holder, string userId, bool switchedOff)
    {
        RunRightsRemovalLog<RunRightsRemoval>.NotRemoved(
            _logger, userId, holder.Kind, holder.Id, Text(holder.RunGrantId), switchedOff, failure.CurrentMessage);
        return failure;
    }
}
