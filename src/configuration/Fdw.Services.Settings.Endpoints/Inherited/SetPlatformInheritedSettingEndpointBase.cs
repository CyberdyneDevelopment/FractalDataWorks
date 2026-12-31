using System.Linq;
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
/// Generic base endpoint for setting the platform's value for a setting and locking it against every tenant or leaving it open
/// (FDW-1579). Only a platform administrator may; setting the value without the lock lifts the platform's own lock.
/// </summary>
public abstract class SetPlatformInheritedSettingEndpointBase : Endpoint<SetPlatformInheritedSettingRequest, InheritedSettingResponse>
{
    private readonly IInheritedSettings _settings;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SetPlatformInheritedSettingEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SetPlatformInheritedSettingEndpointBase"/> class.</summary>
    protected SetPlatformInheritedSettingEndpointBase(ILogger<SetPlatformInheritedSettingEndpointBase> logger, IInheritedSettings settings, IAdministrativeAudit audit, ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _settings = settings;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/platform/settings/{SettingName}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetPlatformInheritedSettingRequest req, CancellationToken ct)
    {
        if (!_systemRoles.IsPlatformAdmin(User))
        {
            InheritedSettingsEndpointLog<SetPlatformInheritedSettingEndpointBase>.PlatformAdministratorRequired(EndpointLogger, SettingScope.PlatformLevel);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(InheritedSettingsEndpointLog<SetPlatformInheritedSettingEndpointBase>.SetPlatformInheritedSettingForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var scope = SettingScope.ForPlatform();
        // The setting as it stood is what the audit records as before, so a read that fails stops the change before anything is written (FDW-5189).
        // It is asked as what is in force: where the platform holds no record yet there is no value before, which is not a failure, and Set creates
        // the record of a declared setting (FDW-8356).
        var before = await _settings.InForce(scope, [req.SettingName], ct).ConfigureAwait(false);
        if (!before.HasSucceeded(out var beforeValue) || beforeValue is not { } held)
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
            held.SingleOrDefault(), setValue).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            InheritedSettingsEndpointLog<SetPlatformInheritedSettingEndpointBase>.ChangeNotAudited(EndpointLogger, "setting", InheritedSettingAudit.ItemOf(scope, req.SettingName), audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(InheritedSettingMap.Of(setValue), ct).ConfigureAwait(false);
    }
}
