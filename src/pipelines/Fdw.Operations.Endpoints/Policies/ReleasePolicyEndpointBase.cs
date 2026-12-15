using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>Releases the open holds of a policy (FDW-9493): the holds a HoldNewRuns policy keeps until released, and any other it keeps open now. The caller is recorded as who released them.</summary>
public abstract class ReleasePolicyEndpointBase : Endpoint<PolicyIdRequest, PolicyReleaseResponse>
{
    private readonly IPolicyHolds _holds;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of the <see cref="ReleasePolicyEndpointBase"/> class.</summary>
    /// <param name="holds">The holds.</param>
    /// <param name="time">The clock the release is stamped with.</param>
    protected ReleasePolicyEndpointBase(IPolicyHolds holds, TimeProvider time)
    {
        _holds = holds;
        _time = time;
    }

    /// <summary>Gets the permission the route needs.</summary>
    protected virtual string WritePolicy => "evaluations:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/policies/{Id}/release");
        Policies(WritePolicy);
        Description(x => x.WithTags("policies"));
        Summary(s =>
        {
            s.Summary = "Release a policy's holds";
            s.Description = "Ends every hold the policy with the Id keeps open, and records the caller as who released them. A policy with none open releases none.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(PolicyIdRequest req, CancellationToken ct)
    {
        if (User.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } actor })
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(GenericResult.Failure(PolicyEndpointLog.ReleaseNotSignedIn(Logger, req.Id)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var released = await _holds.Release(req.Id, actor, _time.GetUtcNow(), ct).ConfigureAwait(false);
        if (released.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(released, HttpContext)).ConfigureAwait(false);
            return;
        }

        PolicyEndpointLog.Released(Logger, req.Id, actor, released.Value);
        await Send.OkAsync(new PolicyReleaseResponse { Released = released.Value }, ct).ConfigureAwait(false);
    }
}
