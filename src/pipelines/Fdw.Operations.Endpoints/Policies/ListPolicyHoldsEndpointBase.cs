using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>Lists the holds and pauses policies keep open now (FDW-9493), in the caller's tenant.</summary>
public abstract class ListPolicyHoldsEndpointBase : EndpointWithoutRequest<PolicyHoldsResponse>
{
    private readonly IPolicyHolds _holds;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of the <see cref="ListPolicyHoldsEndpointBase"/> class.</summary>
    /// <param name="holds">The holds.</param>
    /// <param name="time">The clock "now" is read from.</param>
    protected ListPolicyHoldsEndpointBase(IPolicyHolds holds, TimeProvider time)
    {
        _holds = holds;
        _time = time;
    }

    /// <summary>Gets the permission the route needs.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/policies/holds");
        Policies(ReadPolicy);
        Description(x => x.WithTags("policies"));
        Summary(s =>
        {
            s.Summary = "List the open holds";
            s.Description = "The holds and pauses policies keep open now: a HoldNewRuns policy held for a time or until released, a PauseSchedule policy paused for a time.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        var open = await _holds.Active(_time.GetUtcNow(), ct).ConfigureAwait(false);
        if (!open.HasSucceeded(out var openValue) || openValue is not { } holds)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(open, HttpContext)).ConfigureAwait(false);
            return;
        }

        PolicyEndpointLog<ListPolicyHoldsEndpointBase>.HoldsRead(Logger.ForOwner<ListPolicyHoldsEndpointBase>(), holds.Count);
        await Send.OkAsync(new PolicyHoldsResponse { Holds = [.. holds.Select(PolicyHoldResponse.Of)] }, ct).ConfigureAwait(false);
    }
}
