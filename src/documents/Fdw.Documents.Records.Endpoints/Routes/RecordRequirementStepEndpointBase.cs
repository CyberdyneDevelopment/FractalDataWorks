using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Documents.Records.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>
/// Records a step the signed-in caller took on a requirement (an outcome and an optional comment) and answers it.
/// <c>POST /organizations/{OrganizationId}/document-records/requirements/{RequirementId}/history</c>.
/// </summary>
public abstract class RecordRequirementStepEndpointBase : Endpoint<RecordRequirementStepRequest, RequirementEventResponse>
{
    private readonly IDocumentRecordStores _stores;
    private readonly Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor _caller;

    /// <summary>Initializes a new instance of the <see cref="RecordRequirementStepEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    /// <param name="caller">The signed-in caller, who the step is recorded as.</param>
    protected RecordRequirementStepEndpointBase(ILogger logger, IDocumentRecordStores stores, Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor caller)
    {
        EndpointLogger = logger;
        _stores = stores;
        _caller = caller;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/document-records/requirements/{RequirementId}/history");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(RecordRequirementStepRequest req, CancellationToken ct)
    {
        var found = await _stores.For(req.OrganizationId, ct).ConfigureAwait(false);
        if (found.IsFailure || found.Value is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        var store = found.Value;
        if (_caller.Current is not { IsAuthenticated: true } caller)
        {
            await Send.UnauthorizedAsync(ct).ConfigureAwait(false);
            return;
        }

        var step = new RequirementEventEntry(
            Guid.CreateVersion7(), req.RequirementId, req.Outcome, DateTimeOffset.UtcNow, caller.Username,
            Guid.TryParse(caller.UserId, out var userId) ? userId : null, req.Comment);
        var recorded = await store.RequirementHistory.Record(req.OrganizationId, step, ct).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(recorded, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(RequirementEventResponse.From(step), ct).ConfigureAwait(false);
    }
}
