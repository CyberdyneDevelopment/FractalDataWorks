using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for switching a feature on or off for a tenant: <c>PATCH /tenants/{TenantId}/features/{Feature}</c> (FDW-1580).
/// Who may is decided by the feature service (FDW-2478); the switch is recorded in the administrative audit at the platform level.
/// </summary>
public abstract class SetTenantFeatureEndpointBase : Endpoint<SetTenantFeatureRequest, FeatureResponse>
{
    private readonly IFeatureEnablement _features;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SetTenantFeatureEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SetTenantFeatureEndpointBase"/> class.</summary>
    protected SetTenantFeatureEndpointBase(ILogger<SetTenantFeatureEndpointBase> logger, IFeatureEnablement features, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _features = features;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/tenants/{TenantId}/features/{Feature}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetTenantFeatureRequest req, CancellationToken ct)
    {
        var set = await _features.SetForTenant(req.TenantId, req.Feature, req.Enabled, ct).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue) || setValue is null)
        {
            await Send.ResultAsync(FeatureProblem.Of(set.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = $"{req.TenantId}:{setValue.Name}";
        var audited = await FeatureAudit.Record(_audit, req.Enabled, FeatureState.PlatformLevel, itemId, null).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            FeatureEndpointLog<SetTenantFeatureEndpointBase>.SwitchNotAudited(EndpointLogger, setValue.Name, itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(FeatureMap.Of(setValue), ct).ConfigureAwait(false);
    }
}
