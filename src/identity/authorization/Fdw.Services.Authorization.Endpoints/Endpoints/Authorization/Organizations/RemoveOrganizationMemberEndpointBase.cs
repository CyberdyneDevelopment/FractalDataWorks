using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for taking a person out of an organization (FDW-1593): every access row they hold there is removed.
/// </summary>
public abstract class RemoveOrganizationMemberEndpointBase : Endpoint<OrganizationMemberKeyRequest>
{
    private readonly IOrganizationMembers _members;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<RemoveOrganizationMemberEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="RemoveOrganizationMemberEndpointBase"/> class.</summary>
    protected RemoveOrganizationMemberEndpointBase(ILogger<RemoveOrganizationMemberEndpointBase> logger, IOrganizationMembers members, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _members = members;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/organizations/{OrganizationId}/members/{UserId}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationMemberKeyRequest req, CancellationToken ct)
    {
        // Asked before anything is written: without the store the person would keep their sign-ins (FDW-8406).
        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<RemoveOrganizationMemberEndpointBase>.SignInStoreMissing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var removed = await _members.Remove(req.OrganizationId, req.UserId, ct).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue) || removedValue is null)
        {
            await AnswerNotRemoved(req, revocations, removed.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        // After the store, so no sign-in made in between keeps the access (FDW-8406).
        var ended = await RoleHolderSessions.End(revocations, [req.UserId.ToString()], removedValue, EndpointLogger, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the removal is stored.
        var audited = await OrganizationChangeAudit.Member(_audit, "OrganizationMemberRemoved", req.OrganizationId, req.UserId, removedValue, null).ConfigureAwait(false);
        await Finish(req, ended, audited, ct).ConfigureAwait(false);
    }

    // A removal sent again finds no member. It still ends the person's sign-ins, which a first try may have failed to do (FDW-8406), and
    // answers what the removal answered.
    private async Task AnswerNotRemoved(OrganizationMemberKeyRequest req, ITokenRevocationStore revocations, Result removed, CancellationToken ct)
    {
        if (removed.IsCancelled)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        var absent = await IsNoMember(req, ct).ConfigureAwait(false);
        if (absent.HasSucceeded(out var isNoMember))
        {
            if (isNoMember)
            {
                var ended = await revocations.RevokeAll(req.UserId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
                if (!ended.IsSuccess)
                {
                    await Send.ResultAsync(ResultHttpStatusMapper.Answer(NotEnded(req, ended), HttpContext)).ConfigureAwait(false);
                    return;
                }
            }
        }
        else
        {
            // The refusal of the removal is the whole answer.
            absent.PassUp().LogAndEnd(reason => AuthorizationEndpointLog<RemoveOrganizationMemberEndpointBase>.OrganizationMemberNotLookedUp(EndpointLogger, req.UserId, req.OrganizationId, reason.Message));
        }

        await Send.ResultAsync(RoleChangeRefusal.Of(removed, HttpContext)).ConfigureAwait(false);
    }

    // Whether the caller may change the organization and sees a person who is not in it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> IsNoMember(OrganizationMemberKeyRequest req, CancellationToken ct)
    {
        var mayWrite = await Resolve<IOrganizationScope>().TenantOf(OrganizationRights.Write, req.OrganizationId, ct).ConfigureAwait(false);
        if (!mayWrite.HasSucceeded(out _))
        {
            return mayWrite.PassUp<bool>();
        }

        var members = await _members.List(req.OrganizationId, ct).ConfigureAwait(false);
        if (!members.HasSucceeded(out var membersValue) || membersValue is null)
        {
            return members.PassUp<bool>();
        }

        if (membersValue.Any(member => member.UserId == req.UserId))
        {
            return Result<bool>.Succeeded(false);
        }

        var person = await Resolve<IUserConfigurationProvider>().Get(req.UserId, ct).ConfigureAwait(false);
        return person.HasSucceeded(out var personValue) ? Result<bool>.Succeeded(personValue is not null) : person.PassUp<bool>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result NotEnded(OrganizationMemberKeyRequest req, Result ended)
        => ended.Caused(AuthorizationEndpointLog<RemoveOrganizationMemberEndpointBase>.OrganizationMemberRemovedSignInsNotEnded(EndpointLogger, req.UserId, req.OrganizationId));

    // What follows a stored removal, then the answer: sign-ins that could not be ended are what the caller is told first.
    private async Task Finish(OrganizationMemberKeyRequest req, Result ended, Result audited, CancellationToken ct)
    {
        if (!audited.IsSuccess)
        {
            AuthorizationEndpointLog<RemoveOrganizationMemberEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "removal", req.UserId.ToString(), req.OrganizationId, audited.CurrentMessage);
            Result answer = ended.IsSuccess ? audited : Failure.Combine([NotEnded(req, ended), audited]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        var followed = await AfterRemoved(req.OrganizationId, req.UserId, ct).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            Result answer = followed.IsSuccess ? NotEnded(req, ended) : Failure.Combine([NotEnded(req, ended), followed]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (followed.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(followed, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (followed.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(followed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs after the person's access is removed and the removal is audited. A host overrides it to undo what depended on that access,
    /// for example a default organization the person marked in it. The default does nothing.
    /// </summary>
    /// <param name="organizationId">The organization the person was removed from.</param>
    /// <param name="userId">The person removed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A failure is answered to the caller as the removal's own failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> AfterRemoved(Guid organizationId, Guid userId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Result.Succeeded());
    }
}
