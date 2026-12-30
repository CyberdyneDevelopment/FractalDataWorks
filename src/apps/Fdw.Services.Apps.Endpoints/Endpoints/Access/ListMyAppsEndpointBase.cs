using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Web.RestEndpoints.ErrorMapping;
using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the apps the signed-in person has: <c>GET /users/me/apps</c> (FDW-9997).</summary>
/// <remarks>The route requires a signed-in caller and no permission: the answer is the caller's own.</remarks>
public abstract class ListMyAppsEndpointBase : EndpointWithoutRequest<List<AppResponse>>
{
    private readonly IAppAccessProvider _access;

    /// <summary>Initializes a new instance of the <see cref="ListMyAppsEndpointBase"/> class.</summary>
    /// <param name="access">Reads which apps the caller has.</param>
    protected ListMyAppsEndpointBase(IAppAccessProvider access)
    {
        _access = access;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/users/me/apps");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "List my apps";
            s.Description = "Returns the apps of the signed-in person with the services each is made of, in name order: those of the tenant they act in, without the ones switched off for the organization they act in. Requires no permission.";
        });
        Description(x => x.WithTags("apps"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        var listed = await _access.ForCaller(ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. listedValue!.Select(AppMapper.ToResponse)], ct).ConfigureAwait(false);
    }
}
