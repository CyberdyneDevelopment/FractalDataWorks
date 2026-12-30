using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for lifting the legal hold on a document: <c>POST /organizations/{OrganizationId}/legal-holds/lift</c> (FDW-1575).
/// The document id is in the body because the application's ids may hold slashes. The release is recorded in the administrative audit at
/// the organization level; the hold row stays as the record of who held the document and who released it.
/// </summary>
public abstract class LiftLegalHoldEndpointBase : Endpoint<LiftLegalHoldRequest, LegalHoldResponse>
{
    private readonly ILegalHolds _holds;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<LiftLegalHoldEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="LiftLegalHoldEndpointBase"/> class.</summary>
    protected LiftLegalHoldEndpointBase(
        ILogger<LiftLegalHoldEndpointBase> logger, ILegalHolds holds, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _holds = holds;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/legal-holds/lift");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(LiftLegalHoldRequest req, CancellationToken ct)
    {
        if (User.FindFirst(ClaimDefinitions.sub.Name)?.Value is not { } caller)
        {
            RetentionEndpointLog<LiftLegalHoldEndpointBase>.CallerNotIdentified(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(RetentionEndpointLog<LiftLegalHoldEndpointBase>.LiftLegalHoldForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var lifted = await _holds.Lift(req.OrganizationId, req.DocumentId, caller, ct).ConfigureAwait(false);
        if (!lifted.HasSucceeded(out var liftedValue) || liftedValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(lifted.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = $"{req.OrganizationId}:{req.DocumentId}";
        var audited = await RetentionAudit.Record(_audit, "LegalHoldLifted", "LegalHold", itemId, req.OrganizationId, req.DocumentId, null, null)
            .ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            RetentionEndpointLog<LiftLegalHoldEndpointBase>.ChangeNotAudited(EndpointLogger, "LegalHoldLifted", itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(RetentionMap.Of(liftedValue), ct).ConfigureAwait(false);
    }
}
