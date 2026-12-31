using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>The route that removes the stored rights of a schedule or webhook.</summary>
public abstract class RemoveRunRightsEndpointBase : Endpoint<RemoveRunRightsRequest>
{
    private readonly IRunRightsRemoval _removal;

    /// <summary>Initializes a new instance of the <see cref="RemoveRunRightsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="removal">Removes the rights.</param>
    protected RemoveRunRightsEndpointBase(ILogger logger, IRunRightsRemoval removal)
    {
        EndpointLogger = logger;
        _removal = removal;
    }

    /// <summary>Gets the logger.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/pipelines/run-rights/{Kind}/{HolderId}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:write");
#endif
        Summary(s =>
        {
            s.Summary = "Remove the rights of a schedule or webhook";
            s.Description = "Revokes its grant, removes its run roles and switches it off. For a manager of a workspace that owns what it runs.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(RemoveRunRightsRequest req, CancellationToken ct)
    {
        var removed = await _removal.Remove(req.Kind, req.HolderId, ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
