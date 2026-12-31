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
/// Lists the steps taken on a requirement, oldest first.
/// <c>GET /organizations/{OrganizationId}/document-records/requirements/{RequirementId}/history</c>.
/// </summary>
public abstract class ListRequirementHistoryEndpointBase : Endpoint<RequirementRequest, List<RequirementEventResponse>>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="ListRequirementHistoryEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected ListRequirementHistoryEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/document-records/requirements/{RequirementId}/history");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(RequirementRequest req, CancellationToken ct)
    {
        var found = await _stores.For(req.OrganizationId, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var store) || store is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        var listed = await store.RequirementHistory.List(req.OrganizationId, req.RequirementId, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(listedValue.Select(RequirementEventResponse.From).ToList(), ct).ConfigureAwait(false);
    }
}
