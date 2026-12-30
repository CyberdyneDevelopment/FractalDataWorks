using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The judgment of a stored grant (FDW-6144) that a schedule's fire and a start that names a grant share, so a grant is never judged by two rules: the grant is read, it has
/// not ended and was not revoked, the person may still act in the run's tenant (<see cref="PipelineRunPerson.Judge"/>), and the grant allows every permission the run's roles carry.
/// </summary>
internal static class RunGrantJudgment
{
    /// <summary>Judges a grant and the person it names.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="grants">Reads the grant.</param>
    /// <param name="services">The services the person is judged with.</param>
    /// <param name="time">The clock the grant's end is judged against.</param>
    /// <param name="grantId">The grant.</param>
    /// <param name="subject">The run the grant is judged for.</param>
    /// <param name="tenantId">The run's tenant.</param>
    /// <param name="refusals">The caller's own refusals of a grant that cannot be read, has ended or does not cover the run.</param>
    /// <param name="logger">The logger the person's judgment logs to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The person the grant names; or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<Guid>> Judge<TOwner>(
        IRunGrants grants, IServiceProvider services, TimeProvider time, Guid grantId, RunPersonSubject subject, Guid tenantId, RunGrantRefusals refusals, ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var read = await grants.Read(grantId, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<Guid>();
        }

        if (!read.HasSucceeded(out var readValue) || readValue is not { } grant)
        {
            return Failure.Combine([Failure.From(refusals.NotRead(read.CurrentMessage)), read.PassUp()]);
        }

        if (grant.HasEnded(time.GetUtcNow()))
        {
            return Failure.From(refusals.Ended(grant.IsRevoked ? "was revoked" : $"ended at {grant.ExpiresAt:O}"));
        }

        var carried = await PipelineRunPerson.Judge(services, subject, grant.PersonId, tenantId, logger, cancellationToken).ConfigureAwait(false);
        if (!carried.HasSucceeded(out var carriedValue) || carriedValue is not { } permissions)
        {
            return carried.PassUp<Guid>();
        }

        var notAllowed = grant.NotAllowed(permissions);
        return notAllowed.Count > 0
            ? Failure.From(refusals.NotCovering(string.Join(", ", notAllowed)))
            : Result<Guid>.Succeeded(grant.PersonId);
    }
}
