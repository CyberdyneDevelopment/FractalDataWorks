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
/// Removes a definition of one kind that the organization or, with <c>atTenant=true</c>, its tenant holds.
/// <c>DELETE /organizations/{OrganizationId}/document-records/definitions/{Kind}/{DefinitionId}</c>.
/// </summary>
public abstract class RemoveDocumentDefinitionEndpointBase : Endpoint<RemoveDocumentDefinitionRequest, EmptyResponse>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="RemoveDocumentDefinitionEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected RemoveDocumentDefinitionEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/organizations/{OrganizationId}/document-records/definitions/{Kind}/{DefinitionId}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(RemoveDocumentDefinitionRequest req, CancellationToken ct)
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

        var removed = await kind.Remove(store, req.AtTenant, req.DefinitionId, ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
