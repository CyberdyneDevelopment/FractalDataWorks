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
    protected ILogger EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="RemoveOrganizationMemberEndpointBase"/> class.</summary>
    protected RemoveOrganizationMemberEndpointBase(ILogger logger, IOrganizationMembers members, IAdministrativeAudit audit)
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
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(AuthorizationEndpointLog.SignInStoreMissing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var removed = await _members.Remove(req.OrganizationId, req.UserId, ct).ConfigureAwait(false);
        if (removed.IsFailure || removed.Value is null)
        {
            await AnswerNotRemoved(req, revocations, removed, ct).ConfigureAwait(false);
            return;
        }

        // After the store, so no sign-in made in between keeps the access (FDW-8406).
        var ended = await RoleHolderSessions.End(revocations, [req.UserId.ToString()], removed.Value, EndpointLogger, ct).ConfigureAwait(false);

        // Recorded even when they are not ended: the removal is stored.
        var audited = await OrganizationChangeAudit.Member(_audit, "OrganizationMemberRemoved", req.OrganizationId, req.UserId, removed.Value, null, ct).ConfigureAwait(false);
        if (audited.IsFailure)
        {
            AuthorizationEndpointLog.OrganizationChangeNotAudited(EndpointLogger, "removal", req.UserId.ToString(), req.OrganizationId, audited.CurrentMessage);
        }

        await Finish(req, ended, audited, ct).ConfigureAwait(false);
    }

    // A removal sent again finds no member. It still ends the person's sign-ins, which a first try may have failed to do (FDW-8406), and
    // answers what the removal answered.
    private async Task AnswerNotRemoved(
        OrganizationMemberKeyRequest req, ITokenRevocationStore revocations, IGenericResult removed, CancellationToken ct)
    {
        if (await IsNoMember(req, ct).ConfigureAwait(false))
        {
            var ended = await revocations.RevokeAll(req.UserId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
            if (ended.IsFailure)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                    GenericResult.Caused(ended, AuthorizationEndpointLog.OrganizationMemberRemovedSignInsNotEnded(EndpointLogger, req.UserId, req.OrganizationId)),
                    HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        await Send.ResultAsync(RoleChangeRefusal.Of(removed, HttpContext)).ConfigureAwait(false);
    }

    // Whether the caller may change the organization and sees a person who is not in it. Anything that cannot be read answers no: the
    // refusal of the removal is then the whole answer.
    private async Task<bool> IsNoMember(OrganizationMemberKeyRequest req, CancellationToken ct)
    {
        var mayWrite = await Resolve<IOrganizationScope>().TenantOf(OrganizationRights.Write, req.OrganizationId, ct).ConfigureAwait(false);
        if (mayWrite.IsFailure)
        {
            return false;
        }

        var members = await _members.List(req.OrganizationId, ct).ConfigureAwait(false);
        if (members.IsFailure || members.Value is null || members.Value.Any(member => member.UserId == req.UserId))
        {
            return false;
        }

        var person = await Resolve<IUserConfigurationProvider>().Get(req.UserId, ct).ConfigureAwait(false);
        return person.IsSuccess && person.Value is not null;
    }

    // What follows a stored removal, then the answer: sign-ins that could not be ended are what the caller is told first.
    private async Task Finish(OrganizationMemberKeyRequest req, IGenericResult ended, IGenericResult audited, CancellationToken ct)
    {
        var followed = audited.IsSuccess
            ? await AfterRemoved(req.OrganizationId, req.UserId, ct).ConfigureAwait(false)
            : audited;
        if (ended.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                GenericResult.Caused(ended, AuthorizationEndpointLog.OrganizationMemberRemovedSignInsNotEnded(EndpointLogger, req.UserId, req.OrganizationId)),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        if (audited.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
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
    protected virtual Task<IGenericResult> AfterRemoved(Guid organizationId, Guid userId, CancellationToken cancellationToken)
    {
        return Task.FromResult(GenericResult.Success());
    }
}
