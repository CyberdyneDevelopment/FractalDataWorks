using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Switches an app on or off for a tenant: <c>PATCH /tenants/{TenantId}/apps/{App}</c> (FDW-9996).</summary>
/// <remarks>Whether the caller may change that tenant's list is decided by <see cref="IAppAccessProvider"/>. The switch is recorded in the administrative audit at the platform level.</remarks>
public abstract class SetTenantAppEndpointBase : Endpoint<SetTenantAppRequest, AppStateResponse>
{
    private readonly IAppAccessProvider _access;
    private readonly IAdministrativeAudit _audit;
    private readonly ILogger<SetTenantAppEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetTenantAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="access">Changes which apps a tenant has.</param>
    /// <param name="audit">Records the change.</param>
    protected SetTenantAppEndpointBase(ILogger logger, IAppAccessProvider access, IAdministrativeAudit audit)
    {
        _logger = logger.ForOwner<SetTenantAppEndpointBase>();
        _access = access;
        _audit = audit;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string WritePolicy => "tenants:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/tenants/{TenantId}/apps/{App}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Switch an app on or off for a tenant";
            s.Description = "Gives a tenant an app, or takes it away; the app is found by its name or its slug. The caller must hold tenants:write in that tenant. The switch is audited.";
        });
        Description(x => x.WithTags("tenants"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SetTenantAppRequest req, CancellationToken ct)
    {
        if (req.Enabled is not { } enabled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AppEndpointLog<SetTenantAppEndpointBase>.EnabledRequired(_logger, req.App)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var set = await _access.SetForTenant(req.TenantId, req.App, enabled, ct).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(set, HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = string.Create(CultureInfo.InvariantCulture, $"{req.TenantId}:{setValue!.Name}");
        var audited = await AppAccessAudit.Record(_audit, enabled, AdministrativeLevels.ByName("Platform"), itemId, null, ct).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            AppEndpointLog<SetTenantAppEndpointBase>.SwitchNotAudited(_logger, setValue.Name, itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(AppStateResponse.From(setValue), ct).ConfigureAwait(false);
    }
}
