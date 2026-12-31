using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Generic base endpoint for setting a tenant's value for a setting, locking it against the tenant's organizations or leaving it open
/// (FDW-1579). A platform administrator may for any tenant, anyone else for the tenant they act in; a tenant cannot set a setting the
/// platform locked.
/// </summary>
public abstract class SetTenantInheritedSettingEndpointBase : Endpoint<SetTenantInheritedSettingRequest, InheritedSettingResponse>
{
    private readonly IInheritedSettings _settings;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SetTenantInheritedSettingEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SetTenantInheritedSettingEndpointBase"/> class.</summary>
    protected SetTenantInheritedSettingEndpointBase(ILogger<SetTenantInheritedSettingEndpointBase> logger, IInheritedSettings settings, IAdministrativeAudit audit, ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _settings = settings;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/tenants/{TenantId}/settings/{SettingName}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetTenantInheritedSettingRequest req, CancellationToken ct)
    {
        if (!InheritedSettingCaller.MayActFor(User, req.TenantId, _systemRoles))
        {
            InheritedSettingsEndpointLog<SetTenantInheritedSettingEndpointBase>.OtherTenant(EndpointLogger, req.TenantId);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(InheritedSettingsEndpointLog<SetTenantInheritedSettingEndpointBase>.SetTenantInheritedSettingForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var scope = SettingScope.ForTenant(req.TenantId);
        var before = await _settings.Get(scope, req.SettingName, ct).ConfigureAwait(false);
        // The setting as it stood is what the audit records as before, so a read that fails stops the change before anything is written (FDW-5189).
        if (!before.HasSucceeded(out var beforeValue))
        {
            await Send.ResultAsync(InheritedSettingProblem.Of(before.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var set = await _settings.Set(scope, req.SettingName, req.Value, req.Locked, ct).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue) || setValue is null)
        {
            await Send.ResultAsync(InheritedSettingProblem.Of(set.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var audited = await InheritedSettingAudit.Record(_audit, "SettingSet", scope.Level, InheritedSettingAudit.ItemOf(scope, req.SettingName), null,
            beforeValue, setValue).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            InheritedSettingsEndpointLog<SetTenantInheritedSettingEndpointBase>.ChangeNotAudited(EndpointLogger, "setting", InheritedSettingAudit.ItemOf(scope, req.SettingName), audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(InheritedSettingMap.Of(setValue), ct).ConfigureAwait(false);
    }
}
