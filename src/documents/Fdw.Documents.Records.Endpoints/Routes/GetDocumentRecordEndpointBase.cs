using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Documents.Records.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>
/// Reads one document of an organization; a document the organization does not have is the service's DocumentRecordNotFound, passed up as it was given.
/// <c>GET /organizations/{OrganizationId}/document-records/documents/{DocumentId}</c>.
/// </summary>
public abstract class GetDocumentRecordEndpointBase : Endpoint<DocumentRecordRequest, DocumentRecordResponse>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="GetDocumentRecordEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected GetDocumentRecordEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/document-records/documents/{DocumentId}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(DocumentRecordRequest req, CancellationToken ct)
    {
        var found = await _stores.For(req.OrganizationId, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var store) || store is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await store.Records.Get(req.OrganizationId, req.DocumentId, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(DocumentRecordResponse.From(readValue), ct).ConfigureAwait(false);
    }
}
