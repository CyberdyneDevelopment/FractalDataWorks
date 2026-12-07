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
/// Lists an organization's documents of one document type (<c>?documentType=Contract</c>); a call without one is refused with DocumentTypeMissing (20460).
/// <c>GET /organizations/{OrganizationId}/document-records/documents</c>.
/// </summary>
public abstract class ListDocumentRecordsEndpointBase : Endpoint<ListDocumentRecordsRequest, List<DocumentRecordResponse>>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="ListDocumentRecordsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected ListDocumentRecordsEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/document-records/documents");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(ListDocumentRecordsRequest req, CancellationToken ct)
    {
        var found = await _stores.For(req.OrganizationId, ct).ConfigureAwait(false);
        if (found.IsFailure || found.Value is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(req.DocumentType))
        {
            var missing = GenericResult.Failure(
                Abstractions.Results.DocumentRecordResultCodes.ByName("DocumentTypeMissing"),
                EndpointLogger,
                ResultDetails.Create("Parameter", "documentType"));
            await Send.ResultAsync(DocumentRecordsProblem.Of(missing, HttpContext)).ConfigureAwait(false);
            return;
        }

        var store = found.Value;
        var listed = await store.Records.List(req.OrganizationId, req.DocumentType, ct).ConfigureAwait(false);
        if (listed.IsFailure || listed.Value is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(listed.Value.Select(DocumentRecordResponse.From).ToList(), ct).ConfigureAwait(false);
    }
}
