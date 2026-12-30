using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Operations.Endpoints.Escalation;

/// <summary>
/// Abstract endpoint that resolves an escalation alert (FDW-3863): <c>POST /escalation/alerts/{Id}/resolve</c>, with no body. Who acted is the caller's identity. Answers the alert;
/// 404 when it is not found for the caller's tenant and 409 when its state does not allow it. Needs the permission <c>escalation:acknowledge</c>.
/// </summary>
public abstract class ResolveEscalationAlertEndpointBase : Endpoint<EscalationAlertIdRequest, EscalationAlertResponse>
{
    private readonly IEscalationAlerts _alerts;

    /// <summary>Initializes a new instance of the <see cref="ResolveEscalationAlertEndpointBase"/> class.</summary>
    /// <param name="alerts">The alerts.</param>
    protected ResolveEscalationAlertEndpointBase(IEscalationAlerts alerts)
    {
        _alerts = alerts;
    }

    /// <summary>Configures the route, the permission and the OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post("/escalation/alerts/{Id}/resolve");
        Policies("escalation:acknowledge");
        Summary(s => s.Summary = "Resolve an escalation alert");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc />
    public override async Task HandleAsync(EscalationAlertIdRequest req, CancellationToken ct)
    {
        if (User.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } actor })
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ResolveEscalationAlertEndpointBase>.ResolveEscalationAlertNotSignedIn(Logger.ForOwner<ResolveEscalationAlertEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var done = await _alerts.Resolve(req.Id, actor, ct).ConfigureAwait(false);
        if (!done.HasSucceeded(out var doneValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(done, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (doneValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ResolveEscalationAlertEndpointBase>.ResolveEscalationAlertReturnedNothing(Logger.ForOwner<ResolveEscalationAlertEndpointBase>(), req.Id)), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(EscalationAlertResponse.Of(doneValue), ct).ConfigureAwait(false);
    }
}
