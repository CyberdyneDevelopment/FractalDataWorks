using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Multitenancy.Logging;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;
using Fdw.Services.Organizations.Logging;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for renaming, disabling and enabling an organization: <c>PATCH /organizations/{OrganizationId}</c> (FDW-1758).
/// The caller must act in the tenant that owns the organization, or be a platform administrator. The default organization of a tenant cannot
/// be disabled.
/// </summary>
public abstract class UpdateOrganizationEndpointBase : Endpoint<UpdateOrganizationRequest, OrganizationSummaryResponse>
{
    private readonly IOrganizationWriter _writer;
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<UpdateOrganizationEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="UpdateOrganizationEndpointBase"/> class.</summary>
    protected UpdateOrganizationEndpointBase(
        ILogger<UpdateOrganizationEndpointBase> logger, IOrganizationWriter writer, IOrganizationConfigurationProvider organizations, IAdministrativeAudit audit, ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _writer = writer;
        _organizations = organizations;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/organizations/{OrganizationId}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(UpdateOrganizationRequest req, CancellationToken ct)
    {
        var before = (await _organizations.Get(req.OrganizationId, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(OrganizationLookupLog<UpdateOrganizationEndpointBase>.OrganizationNotFound(EndpointLogger, req.OrganizationId)));
        if (!before.HasSucceeded(out var beforeValue) || beforeValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(before.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!FeatureCaller.MayActFor(User, beforeValue.TenantId, _systemRoles))
        {
            OrganizationAdminEndpointLog<UpdateOrganizationEndpointBase>.OtherTenant(EndpointLogger, beforeValue.TenantId);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrganizationAdminEndpointLog<UpdateOrganizationEndpointBase>.UpdateOrganizationForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Sign-ins end on every request that sets it inactive, so one sent again after a failure ends them then (FDW-8406).
        IReadOnlyList<Guid> people = [];
        if (req.IsActive == false)
        {
            var affected = await Affected(beforeValue.TenantId, req.OrganizationId, ct).ConfigureAwait(false);
            if (!affected.HasSucceeded(out var affectedValue) || affectedValue is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(affected, HttpContext)).ConfigureAwait(false);
                return;
            }

            people = affectedValue;
        }

        var written = await _writer.Update(req.OrganizationId, new OrganizationChange(req.Name, req.IsActive), ct).ConfigureAwait(false);
        if (written.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(written, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!written.IsSuccess)
        {
            await Send.ResultAsync(TenantProblem.Of(written, HttpContext)).ConfigureAwait(false);
            return;
        }

        var ended = req.IsActive == false
            ? await EndSignIns(req.OrganizationId, people, ct).ConfigureAwait(false)
            : Result.Succeeded();
        await Answer(beforeValue, req, ended, ct).ConfigureAwait(false);
    }

    // The parts of the request that change the organization, as (kind, old, new); a part equal to what the organization has is not a change.
    private static List<(string Kind, string? Old, string New)> Changes(IOrganizationImplementationConfiguration before, UpdateOrganizationRequest req)
    {
        var changes = new List<(string, string?, string)>();
        if (req.Name is { } name && !string.Equals(name, before.Name, StringComparison.Ordinal))
            changes.Add(("OrganizationRenamed", before.Name, name));
        if (req.IsActive is { } active && active != before.IsActive)
            changes.Add((active ? "OrganizationEnabled" : "OrganizationDisabled", before.IsActive.ToString(), active.ToString()));
        return changes;
    }

    // Records each change, then answers with the organization as the rest of the system reads it now.
    private async Task Answer(IOrganizationImplementationConfiguration before, UpdateOrganizationRequest req, Result ended, CancellationToken ct)
    {
        var changes = Changes(before, req);
        foreach (var (kind, oldValue, newValue) in changes)
        {
            var audited = await OrganizationChangeAudit.Record(_audit, kind, req.OrganizationId, oldValue, newValue).ConfigureAwait(false);
            if (!audited.IsSuccess)
            {
                OrganizationAdminEndpointLog<UpdateOrganizationEndpointBase>.ChangeNotAudited(EndpointLogger, req.OrganizationId, audited.CurrentMessage);
                Result answer = ended.IsSuccess ? audited : Failure.Combine([ended, audited]);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        // Recorded even when not every sign-in ended: the change is stored.
        if (!ended.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(ended, HttpContext)).ConfigureAwait(false);
            return;
        }

        OrganizationAdminEndpointLog<UpdateOrganizationEndpointBase>.OrganizationChanged(EndpointLogger, req.OrganizationId, string.Join(", ", changes.ConvertAll(change => change.Kind)));
        var after = (await _organizations.Get(req.OrganizationId, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(OrganizationLookupLog<UpdateOrganizationEndpointBase>.OrganizationNotFound(EndpointLogger, req.OrganizationId)));
        if (!after.HasSucceeded(out var afterValue) || afterValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(after.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(OrganizationMap.Of(afterValue), ct).ConfigureAwait(false);
    }

    // What must be there, and who is affected, before the change is written (FDW-8406).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Guid>>> Affected(Guid tenantId, Guid organizationId, CancellationToken ct)
    {
        if (TryResolve<ITokenRevocationStore>() is null)
            return Failure.From(TenantEndpointLog<UpdateOrganizationEndpointBase>.SignInStoreMissing(EndpointLogger, organizationId));

        if (TryResolve<ITenantMembers>() is not { } members)
            return Failure.From(TenantEndpointLog<UpdateOrganizationEndpointBase>.TenantMembersMissing(EndpointLogger, organizationId));

        return await members.OfOrganization(tenantId, organizationId, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> EndSignIns(Guid organizationId, IReadOnlyList<Guid> people, CancellationToken ct)
    {
        var ended = await TenantSignIns.End(Resolve<ITokenRevocationStore>(), people, ct).ConfigureAwait(false);
        return ended.IsSuccess
            ? ended
            : ended.Caused(TenantEndpointLog<UpdateOrganizationEndpointBase>.SignInsNotEnded(EndpointLogger, organizationId, ended.CurrentMessage));
    }
}
