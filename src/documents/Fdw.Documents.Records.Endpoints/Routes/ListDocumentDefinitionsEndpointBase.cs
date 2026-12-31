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
/// Lists an organization's definitions of one kind: the platform's, its tenant's and its own rows, each with its level and whether it is in force.
/// <c>GET /organizations/{OrganizationId}/document-records/definitions/{Kind}</c>.
/// </summary>
public abstract class ListDocumentDefinitionsEndpointBase : Endpoint<DocumentDefinitionsRequest, DocumentDefinitionsResponse>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="ListDocumentDefinitionsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected ListDocumentDefinitionsEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/document-records/definitions/{Kind}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(DocumentDefinitionsRequest req, CancellationToken ct)
    {
        var found = await _stores.For(req.OrganizationId, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(found.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var store = foundValue;
        var kind = ((DocumentDefinitionKindBase)DocumentDefinitionKinds.ByName(req.Kind));
        if (ReferenceEquals(kind, DocumentDefinitionKinds.NotFound))
        {
            var unknown = Failure.From(
                Abstractions.Results.DocumentRecordResultCodes.ByName("DocumentDefinitionKindUnknown"),
                EndpointLogger,
                ResultDetails.Create("Kind", req.Kind, "Kinds", string.Join(", ", DocumentDefinitionKinds.All().Select(option => option.Name))));
            await Send.ResultAsync(DocumentRecordsProblem.Of(unknown, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await kind.Read(store, EndpointLogger, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(read.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new DocumentDefinitionsResponse { Kind = kind.Name, Definitions = readValue }, ct).ConfigureAwait(false);
    }
}
