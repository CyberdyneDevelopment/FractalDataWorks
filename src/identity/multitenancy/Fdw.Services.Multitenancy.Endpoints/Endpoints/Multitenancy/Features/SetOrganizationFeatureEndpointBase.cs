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
/// Generic base endpoint for switching a feature on or off for an organization:
/// <c>PATCH /organizations/{OrganizationId}/features/{Feature}</c> (FDW-1580). Who may is decided by the feature service
/// (FDW-2474); a feature the platform has not switched on for the tenant cannot be switched on for its organizations. The switch is
/// recorded in the administrative audit at the organization level, naming the organization.
/// </summary>
public abstract class SetOrganizationFeatureEndpointBase : Endpoint<SetOrganizationFeatureRequest, FeatureResponse>
{
    private readonly IFeatureEnablement _features;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SetOrganizationFeatureEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SetOrganizationFeatureEndpointBase"/> class.</summary>
    protected SetOrganizationFeatureEndpointBase(
        ILogger<SetOrganizationFeatureEndpointBase> logger, IFeatureEnablement features, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _features = features;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/organizations/{OrganizationId}/features/{Feature}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetOrganizationFeatureRequest req, CancellationToken ct)
    {
        var set = await _features.SetForOrganization(req.OrganizationId, req.Feature, req.Enabled, ct).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue) || setValue is null)
        {
            await Send.ResultAsync(FeatureProblem.Of(set.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = $"{req.OrganizationId}:{setValue.Name}";
        var audited = await FeatureAudit.Record(_audit, req.Enabled, FeatureState.OrganizationLevel, itemId, req.OrganizationId).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            FeatureEndpointLog<SetOrganizationFeatureEndpointBase>.SwitchNotAudited(EndpointLogger, setValue.Name, itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(FeatureMap.Of(setValue), ct).ConfigureAwait(false);
    }
}
