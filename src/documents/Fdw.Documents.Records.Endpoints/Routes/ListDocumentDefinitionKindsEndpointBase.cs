using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>
/// Lists the kinds of document definition, the values of <c>{Kind}</c> in the definition routes. The kinds are fixed by code, so the answer needs no store.
/// <c>GET /organizations/{OrganizationId}/document-records/definition-kinds</c>.
/// </summary>
public abstract class ListDocumentDefinitionKindsEndpointBase : Endpoint<DocumentRecordsRequest, DocumentDefinitionKindsResponse>
{
    /// <summary>Initializes a new instance of the <see cref="ListDocumentDefinitionKindsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    protected ListDocumentDefinitionKindsEndpointBase(ILogger logger)
    {
        EndpointLogger = logger;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/document-records/definition-kinds");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override Task HandleAsync(DocumentRecordsRequest req, CancellationToken ct) =>
        Send.OkAsync(new DocumentDefinitionKindsResponse { Kinds = [.. DocumentDefinitionKinds.All().Select(kind => kind.Name)] }, ct);
}
