using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.Extensions.Logging;
using Fdw.Services.Tenants;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for listing the implementations a tenant may be created as: <c>GET /tenants/implementations</c> (FDW-9989).
/// </summary>
/// <remarks>
/// The list is the tenant implementation collection, so a console never holds its own copy. The Global implementation is left out: there is
/// one global tenant, and the tenant writer refuses a second.
/// </remarks>
public abstract class ListTenantImplementationsEndpointBase : EndpointWithoutRequest<TenantImplementationsResponse>
{
    /// <summary>Gets the logger instance.</summary>
    protected ILogger EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="ListTenantImplementationsEndpointBase"/> class.</summary>
    protected ListTenantImplementationsEndpointBase(ILogger logger)
    {
        EndpointLogger = logger;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/tenants/implementations");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        await Send.OkAsync(
            new TenantImplementationsResponse
            {
                Implementations = [.. TenantTypes.All().Values.Where(implementation => !implementation.IsGlobal).Select(implementation => new TenantImplementationEntry
                {
                    Name = implementation.Name, Description = implementation.Description,
                    IsSelectable = implementation.IsSelectable, IsPermanent = implementation.IsPermanent,
                })],
            }, ct).ConfigureAwait(false);
    }
}
