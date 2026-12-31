using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for running the retention job for an organization: <c>POST /organizations/{OrganizationId}/retention/run</c>
/// (FDW-1575). The job ends the documents past their deadline that are not under a legal hold, by asking the application's
/// <see cref="IRetainedDocuments"/>, and each document ended is recorded in the administrative audit at the organization level. A
/// schedule can call this route.
/// </summary>
public abstract class RunRetentionEndpointBase : Endpoint<OrganizationRetentionRequest, RetentionRunResponse>
{
    private readonly IRetentionKeeper _keeper;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<RunRetentionEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="RunRetentionEndpointBase"/> class.</summary>
    protected RunRetentionEndpointBase(
        ILogger<RunRetentionEndpointBase> logger, IRetentionKeeper keeper, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _keeper = keeper;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/retention/run");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationRetentionRequest req, CancellationToken ct)
    {
        var ran = await _keeper.Run(req.OrganizationId, DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
        if (!ran.HasSucceeded(out var ranValue) || ranValue is not { } report)
        {
            await Send.ResultAsync(TenantProblem.Of(ran.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var audited = await AuditEnded(req.OrganizationId, report).ConfigureAwait(false);
        if (audited.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            // The run is over, so the answer's own failure comes first: its status and text say so, whatever the audit failed with.
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                Failure.Combine([Failure.From(RetentionEndpointLog<RunRetentionEndpointBase>.RunRetentionAuditNotEnded(EndpointLogger, req.OrganizationId)), audited]),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(RetentionMap.Of(report), ct).ConfigureAwait(false);
    }

    // Records every document the run ended, so none ended goes unrecorded when one entry fails; a failure holds each entry that could not be recorded.
    // Why no token: what the run ended has already taken effect, so each record runs to the end (RecordCommitted, FDW-7895).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [RunsToCompletion("The change is committed; a stop would leave it without its audit record.")]
    private async Task<Result> AuditEnded(Guid organizationId, RetentionRunReport report)
    {
        List<Result> notRecorded = [];
        foreach (var outcome in report.Ended)
        {
            var itemId = $"{organizationId}:{outcome.DocumentId}";
            var audited = await RetentionAudit.Record(_audit, "DocumentRetentionEnded", "Document", itemId, organizationId, outcome.DocumentId, outcome.EndAction,
                $"Type '{outcome.DocumentType}' reached the end of its retention period").ConfigureAwait(false);
            if (!audited.IsSuccess)
            {
                notRecorded.Add(audited.Caused(RetentionEndpointLog<RunRetentionEndpointBase>.ChangeNotAudited(EndpointLogger, "DocumentRetentionEnded", itemId, audited.CurrentMessage)));
            }
        }

        return notRecorded.Count == 0 ? Result.Succeeded() : Failure.Combine(notRecorded);
    }
}
