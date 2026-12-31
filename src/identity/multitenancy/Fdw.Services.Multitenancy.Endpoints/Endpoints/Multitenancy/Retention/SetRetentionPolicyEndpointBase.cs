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
/// Generic base endpoint for setting the retention policy of a document type:
/// <c>POST /organizations/{OrganizationId}/retention/policies/{DocumentType}</c> (FDW-1575). The policy is recorded in the administrative
/// audit at the organization level.
/// </summary>
public abstract class SetRetentionPolicyEndpointBase : Endpoint<SetRetentionPolicyRequest, RetentionPolicyResponse>
{
    private readonly IRetentionPolicies _policies;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SetRetentionPolicyEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SetRetentionPolicyEndpointBase"/> class.</summary>
    protected SetRetentionPolicyEndpointBase(
        ILogger<SetRetentionPolicyEndpointBase> logger, IRetentionPolicies policies, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _policies = policies;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/retention/policies/{DocumentType}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SetRetentionPolicyRequest req, CancellationToken ct)
    {
        var set = await _policies.Set(
            req.OrganizationId, new NewRetentionPolicy(req.DocumentType, req.Years, req.Months, req.Days, req.StartField, req.EndAction), ct)
            .ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue) || setValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(set.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = $"{req.OrganizationId}:{setValue.DocumentType}";
        var audited = await RetentionAudit.Record(_audit, "RetentionPolicySet", "RetentionPolicy", itemId, req.OrganizationId, null,
            $"{setValue.Years}y {setValue.Months}m {setValue.Days}d from '{setValue.StartField}', then '{setValue.EndAction}'", null).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            RetentionEndpointLog<SetRetentionPolicyEndpointBase>.ChangeNotAudited(EndpointLogger, "RetentionPolicySet", itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(RetentionMap.Of(setValue), ct).ConfigureAwait(false);
    }
}
