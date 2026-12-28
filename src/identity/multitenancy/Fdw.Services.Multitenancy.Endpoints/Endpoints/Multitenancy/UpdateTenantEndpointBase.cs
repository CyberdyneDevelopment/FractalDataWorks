using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Clients.Models;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for renaming, disabling, enabling or re-connecting a tenant (FDW-1578).
/// </summary>
/// <remarks>
/// Only a platform administrator changes a tenant. A part the request leaves out keeps its value. Each part that changes is recorded in
/// the audit with its old and new value; a request that changes nothing records nothing.
/// </remarks>
public abstract class UpdateTenantEndpointBase : Endpoint<UpdateTenantRequest, TenantDetailPayload>
{
    private readonly ITenantWriter _writer;
    private readonly ITenantProvider _tenants;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="UpdateTenantEndpointBase"/> class.</summary>
    protected UpdateTenantEndpointBase(
        ILogger logger,
        ITenantWriter writer,
        ITenantProvider tenants,
        IAdministrativeAudit audit,
        ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _writer = writer;
        _tenants = tenants;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/tenants/{Id}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(UpdateTenantRequest req, CancellationToken ct)
    {
        if (!_systemRoles.IsPlatformAdmin(User))
        {
            TenantEndpointLog.PlatformAdministratorRequired(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(TenantEndpointLog.UpdateTenantForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var before = await _tenants.Get(req.Id, ct).ConfigureAwait(false);
        if (before.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(before, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (before.Value is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(TenantEndpointLog.UpdateTenantTenantNotFound(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Sign-ins end on every request that sets it inactive, so one sent again after a failure ends them then (FDW-8406).
        IReadOnlyList<Guid> people = [];
        if (req.IsActive == false)
        {
            var affected = await Affected(req.Id, ct).ConfigureAwait(false);
            if (affected.IsFailure || affected.Value is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(affected, HttpContext)).ConfigureAwait(false);
                return;
            }

            people = affected.Value;
        }

        var written = await _writer.Update(req.Id, new TenantChange(req.Name, req.IsActive, req.ConnectionName), ct).ConfigureAwait(false);
        if (written.IsFailure)
        {
            await Send.ResultAsync(TenantProblem.Of(written, HttpContext)).ConfigureAwait(false);
            return;
        }

        var ended = req.IsActive == false
            ? await EndSignIns(req.Id, people, ct).ConfigureAwait(false)
            : GenericResult.Success();
        await Answer(before.Value, req, ended, ct).ConfigureAwait(false);
    }

    // The parts of the request that change the tenant, as (kind, old, new); a part equal to what the tenant has is not a change.
    private static List<(string Kind, string? Old, string New)> Changes(ITenant before, UpdateTenantRequest req)
    {
        var changes = new List<(string, string?, string)>();
        if (req.Name is { } name && !string.Equals(name, before.DisplayName, StringComparison.Ordinal))
            changes.Add(("TenantRenamed", before.DisplayName, name));
        if (req.IsActive is { } active && active != before.IsActive)
            changes.Add((active ? "TenantEnabled" : "TenantDisabled", before.IsActive.ToString(), active.ToString()));
        if (req.ConnectionName is { } connection && !string.Equals(connection, before.ConnectionName, StringComparison.Ordinal))
            changes.Add(("TenantConnectionChanged", before.ConnectionName, connection));
        return changes;
    }

    // Records each change, then answers with the tenant as the rest of the system reads it now.
    private async Task Answer(ITenant before, UpdateTenantRequest req, IGenericResult ended, CancellationToken ct)
    {
        var changes = Changes(before, req);
        foreach (var (kind, oldValue, newValue) in changes)
        {
            var audited = await TenantChangeAudit.Record(_audit, kind, req.Id, oldValue, newValue, ct).ConfigureAwait(false);
            if (audited.IsFailure)
            {
                TenantEndpointLog.ChangeNotAudited(EndpointLogger, req.Id, audited.CurrentMessage);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        // Recorded even when not every sign-in ended: the change is stored.
        if (ended.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(ended, HttpContext)).ConfigureAwait(false);
            return;
        }

        TenantEndpointLog.TenantChanged(EndpointLogger, req.Id, string.Join(", ", changes.ConvertAll(change => change.Kind)));
        var after = await _tenants.Get(req.Id, ct).ConfigureAwait(false);
        if (!after.IsSuccess || after.Value is null)
        {
            await Send.ResultAsync(TenantProblem.Of(after, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new TenantDetailPayload
        {
            Id = after.Value.Id,
            Name = after.Value.DisplayName,
            Slug = after.Value.Slug,
            IsActive = after.Value.IsActive,
            ConnectionName = after.Value.ConnectionName,
            AvailableRoles = [.. after.Value.AvailableRoles],
        }, ct).ConfigureAwait(false);
    }

    // What must be there, and who is affected, before the change is written (FDW-8406).
    private async Task<IGenericResult<IReadOnlyList<Guid>>> Affected(Guid tenantId, CancellationToken ct)
    {
        if (TryResolve<ITokenRevocationStore>() is null)
            return GenericResult<IReadOnlyList<Guid>>.Failure(TenantEndpointLog.SignInStoreMissing(EndpointLogger, tenantId));

        if (TryResolve<ITenantMembers>() is not { } members)
            return GenericResult<IReadOnlyList<Guid>>.Failure(TenantEndpointLog.TenantMembersMissing(EndpointLogger, tenantId));

        return await TenantSignIns.OfTenant(members, TryResolve<IUserConfigurationProvider>(), tenantId, ct).ConfigureAwait(false);
    }

    private async Task<IGenericResult> EndSignIns(Guid tenantId, IReadOnlyList<Guid> people, CancellationToken ct)
    {
        var ended = await TenantSignIns.End(Resolve<ITokenRevocationStore>(), people, ct).ConfigureAwait(false);
        return ended.IsFailure
            ? GenericResult.Caused(ended, TenantEndpointLog.SignInsNotEnded(EndpointLogger, tenantId, ended.CurrentMessage))
            : GenericResult.Success();
    }
}
