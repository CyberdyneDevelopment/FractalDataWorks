using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Web.RestEndpoints.ErrorMapping;
using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the apps an organization's tenant has, with whether the organization has each: <c>GET /organizations/{OrganizationId}/apps</c> (FDW-9997).</summary>
/// <remarks>Whether the caller may read that organization's list is decided by <see cref="IAppAccessProvider"/>.</remarks>
public abstract class ListOrganizationAppsEndpointBase : Endpoint<OrganizationAppsRequest, List<AppStateResponse>>
{
    private readonly IAppAccessProvider _access;

    /// <summary>Initializes a new instance of the <see cref="ListOrganizationAppsEndpointBase"/> class.</summary>
    /// <param name="access">Reads which apps an organization has.</param>
    protected ListOrganizationAppsEndpointBase(IAppAccessProvider access)
    {
        _access = access;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "organizations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/apps");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "List an organization's apps";
            s.Description = "Returns the apps the organization's tenant has, in name order, each with whether the organization has it too. The caller must hold organizations:read for the organization.";
        });
        Description(x => x.WithTags("organizations"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationAppsRequest req, CancellationToken ct)
    {
        var listed = await _access.ForOrganization(req.OrganizationId, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. listedValue!.Select(AppStateResponse.From)], ct).ConfigureAwait(false);
    }
}
