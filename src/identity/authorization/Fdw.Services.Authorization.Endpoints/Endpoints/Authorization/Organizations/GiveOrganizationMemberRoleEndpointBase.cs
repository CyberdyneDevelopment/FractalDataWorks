using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for giving a person a role in an organization, adding them or changing the role they hold there (FDW-1593).
/// </summary>
/// <remarks>The person must already have an account. A person holds one role in an organization; the one given replaces the old.</remarks>
public abstract class GiveOrganizationMemberRoleEndpointBase : Endpoint<OrganizationMemberRequest, OrganizationMemberResponse>
{
    private readonly IOrganizationMembers _members;
    private readonly IUserConfigurationProvider _users;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<GiveOrganizationMemberRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="GiveOrganizationMemberRoleEndpointBase"/> class.</summary>
    protected GiveOrganizationMemberRoleEndpointBase(ILogger<GiveOrganizationMemberRoleEndpointBase> logger, IOrganizationMembers members, IUserConfigurationProvider users, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _members = members;
        _users = users;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/members/{UserId}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationMemberRequest req, CancellationToken ct)
    {
        var person = await _users.Get(req.UserId, ct).ConfigureAwait(false);
        if (!person.HasSucceeded(out var personValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(person, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (personValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GiveOrganizationMemberRoleEndpointBase>.GiveOrganizationMemberRoleUserNotFound(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GiveOrganizationMemberRoleEndpointBase>.SignInStoreMissing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var given = await _members.Give(req.OrganizationId, req.UserId, req.RoleName, ct).ConfigureAwait(false);
        if (!given.HasSucceeded(out var givenValue) || givenValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(given.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var change = givenValue;

        // Someone who held a role there may hold sign-ins carrying it. Ended after the store, on every such change (FDW-8406).
        var ended = change.PreviousRole is null
            ? Result.Succeeded()
            : await RoleHolderSessions.End(revocations, [req.UserId.ToString()], change.Role, EndpointLogger, ct).ConfigureAwait(false);
        var audited = await OrganizationChangeAudit.Member(_audit,
            change.PreviousRole is null ? "OrganizationMemberAdded" : "OrganizationMemberRoleChanged",
            req.OrganizationId, req.UserId, change.PreviousRole, change.Role).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            var notEnded = ended.Caused(AuthorizationEndpointLog<GiveOrganizationMemberRoleEndpointBase>.OrganizationMemberRoleSignInsNotEnded(EndpointLogger, req.UserId, change.Role, req.OrganizationId));
            Result answer = audited.IsSuccess
                ? notEnded
                : Failure.Combine([notEnded, audited.Caused(AuthorizationEndpointLog<GiveOrganizationMemberRoleEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "membership", req.UserId.ToString(), req.OrganizationId, audited.CurrentMessage))]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            AuthorizationEndpointLog<GiveOrganizationMemberRoleEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "membership", req.UserId.ToString(), req.OrganizationId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new OrganizationMemberResponse { UserId = req.UserId, RoleName = change.Role }, ct).ConfigureAwait(false);
    }
}
