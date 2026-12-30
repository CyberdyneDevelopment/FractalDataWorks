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
/// Saves a definition of one kind, new or changed, at the organization or, with <c>atTenant=true</c>, at its tenant. A level above that locked the code refuses it.
/// <c>POST /organizations/{OrganizationId}/document-records/definitions/{Kind}</c>.
/// </summary>
public abstract class SaveDocumentDefinitionEndpointBase : Endpoint<SaveDocumentDefinitionRequest, object>
{
    private readonly IDocumentRecordStores _stores;

    /// <summary>Initializes a new instance of the <see cref="SaveDocumentDefinitionEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stores">Finds an organization's document records.</param>
    protected SaveDocumentDefinitionEndpointBase(ILogger logger, IDocumentRecordStores stores)
    {
        EndpointLogger = logger;
        _stores = stores;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/{OrganizationId}/document-records/definitions/{Kind}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SaveDocumentDefinitionRequest req, CancellationToken ct)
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

        var saved = await kind.Save(store, req.AtTenant, req.Definition, EndpointLogger, ct).ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue) || savedValue is null)
        {
            await Send.ResultAsync(DocumentRecordsProblem.Of(saved.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(savedValue, ct).ConfigureAwait(false);
    }
}
