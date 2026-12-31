using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Web.RestEndpoints.ErrorMapping;
using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the apps with whether a tenant has each: <c>GET /tenants/{TenantId}/apps</c> (FDW-9996).</summary>
/// <remarks>Whether the caller may read that tenant's list is decided by <see cref="IAppAccessProvider"/>.</remarks>
public abstract class ListTenantAppsEndpointBase : Endpoint<TenantAppsRequest, List<AppStateResponse>>
{
    private readonly IAppAccessProvider _access;

    /// <summary>Initializes a new instance of the <see cref="ListTenantAppsEndpointBase"/> class.</summary>
    /// <param name="access">Reads which apps a tenant has.</param>
    protected ListTenantAppsEndpointBase(IAppAccessProvider access)
    {
        _access = access;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "tenants:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/tenants/{TenantId}/apps");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "List a tenant's apps";
            s.Description = "Returns the apps in name order, each with whether the tenant has it. The caller must hold tenants:read in that tenant.";
        });
        Description(x => x.WithTags("tenants"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(TenantAppsRequest req, CancellationToken ct)
    {
        var listed = await _access.ForTenant(req.TenantId, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. listedValue!.Select(AppStateResponse.From)], ct).ConfigureAwait(false);
    }
}
