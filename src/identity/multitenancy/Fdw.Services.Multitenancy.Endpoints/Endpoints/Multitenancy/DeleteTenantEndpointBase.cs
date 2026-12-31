using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a company: <c>DELETE /tenants/{Id}</c> (FDW-1759). The company is marked deleted and disabled
/// out of every list and sign-in, but nothing it holds is removed, so a platform administrator can restore it. Only a disabled company can be
/// deleted, and never the global one.
/// </summary>
public abstract class DeleteTenantEndpointBase : Endpoint<TenantKeyRequest>
{
    private readonly ITenantWriter _writer;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<DeleteTenantEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="DeleteTenantEndpointBase"/> class.</summary>
    protected DeleteTenantEndpointBase(ILogger<DeleteTenantEndpointBase> logger, ITenantWriter writer, IAdministrativeAudit audit, ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _writer = writer;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/tenants/{Id}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(TenantKeyRequest req, CancellationToken ct)
    {
        if (!_systemRoles.IsPlatformAdmin(User))
        {
            TenantEndpointLog<DeleteTenantEndpointBase>.PlatformAdministratorRequired(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<DeleteTenantEndpointBase>.DeleteTenantForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var affected = await Affected(req.Id, ct).ConfigureAwait(false);
        if (!affected.HasSucceeded(out var people) || people is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(affected, HttpContext)).ConfigureAwait(false);
            return;
        }

        var written = await _writer.SetDeleted(req.Id, true, ct).ConfigureAwait(false);
        if (written.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(written, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (written.IsFailure)
        {
            await Send.ResultAsync(TenantProblem.Of(written, HttpContext)).ConfigureAwait(false);
            return;
        }

        var ended = await EndSignIns(req.Id, people, ct).ConfigureAwait(false);
        var audited = await TenantChangeAudit.Record(_audit, "TenantDeleted", req.Id, "False", "True").ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            TenantEndpointLog<DeleteTenantEndpointBase>.ChangeNotAudited(EndpointLogger, req.Id, audited.CurrentMessage);
            Result answer = ended.IsSuccess ? audited : Failure.Combine([ended, audited]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!ended.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(ended, HttpContext)).ConfigureAwait(false);
            return;
        }

        TenantEndpointLog<DeleteTenantEndpointBase>.TenantChanged(EndpointLogger, req.Id, "TenantDeleted");
        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    // What must be there, and who is affected, before the change is written (FDW-8406).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Guid>>> Affected(Guid tenantId, CancellationToken ct)
    {
        if (TryResolve<ITokenRevocationStore>() is null)
            return Failure.From(TenantEndpointLog<DeleteTenantEndpointBase>.SignInStoreMissing(EndpointLogger, tenantId));

        if (TryResolve<ITenantMembers>() is not { } members)
            return Failure.From(TenantEndpointLog<DeleteTenantEndpointBase>.TenantMembersMissing(EndpointLogger, tenantId));

        return await TenantSignIns.OfTenant(members, TryResolve<IUserConfigurationProvider>(), tenantId, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> EndSignIns(Guid tenantId, IReadOnlyList<Guid> people, CancellationToken ct)
    {
        var ended = await TenantSignIns.End(Resolve<ITokenRevocationStore>(), people, ct).ConfigureAwait(false);
        return ended.IsSuccess
            ? ended
            : ended.Caused(TenantEndpointLog<DeleteTenantEndpointBase>.SignInsNotEnded(EndpointLogger, tenantId, ended.CurrentMessage));
    }
}
