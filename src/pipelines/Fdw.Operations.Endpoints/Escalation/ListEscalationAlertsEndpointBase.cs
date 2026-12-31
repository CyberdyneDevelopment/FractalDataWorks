using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Pagination;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Operations.Endpoints.Escalation;

/// <summary>
/// Abstract endpoint that lists the alerts escalation policies walk (FDW-3863): <c>GET /escalation/alerts</c>, newest first, narrowed by the query and paged by <c>skip</c> and
/// <c>take</c>. Needs the permission <c>escalation:read</c>; the alerts of other tenants are not listed.
/// </summary>
public abstract class ListEscalationAlertsEndpointBase : Endpoint<EscalationAlertListRequest, EscalationAlertListResponse>
{
    private readonly IEscalationAlerts _alerts;

    /// <summary>Initializes a new instance of the <see cref="ListEscalationAlertsEndpointBase"/> class.</summary>
    /// <param name="alerts">The alerts.</param>
    protected ListEscalationAlertsEndpointBase(IEscalationAlerts alerts)
    {
        _alerts = alerts;
    }

    /// <summary>Configures the route, the permission and the OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get("/escalation/alerts");
        Policies("escalation:read");
        Summary(s => s.Summary = "List escalation alerts");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc />
    public override async Task HandleAsync(EscalationAlertListRequest req, CancellationToken ct)
    {
        if (req.State is not null && req.Open is not null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ListEscalationAlertsEndpointBase>.ListEscalationAlertsStateAndOpenTogether(Logger.ForOwner<ListEscalationAlertsEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var listed = await _alerts.List(req.State, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (listedValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ListEscalationAlertsEndpointBase>.ListEscalationAlertsReturnedNothing(Logger.ForOwner<ListEscalationAlertsEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why the shared mechanism: the page the caller asked for, the default and the largest page are the settings every list endpoint reads, and a setting that is not set fails the
        // call and names it, so no page size is assumed here.
        var paging = await PaginationQuery.Resolve(HttpContext, Logger.ForOwner<ListEscalationAlertsEndpointBase>(), req.Skip.GetValueOrDefault(), req.Take, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(paging, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (pagingValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ListEscalationAlertsEndpointBase>.ListEscalationAlertsPagingReturnedNothing(Logger.ForOwner<ListEscalationAlertsEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var refresh = await RefreshSeconds(ct).ConfigureAwait(false);
        if (!refresh.HasSucceeded(out var refreshValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(refresh, HttpContext)).ConfigureAwait(false);
            return;
        }

        var matching = listedValue.Where(alert => Matches(alert, req)).ToList();
        await Send.OkAsync(
            new EscalationAlertListResponse
            {
                Items = [.. matching.Skip(pagingValue.Skip).Take(pagingValue.Take).Select(EscalationAlertResponse.Of)],
                Total = matching.Count,
                Skip = pagingValue.Skip,
                Take = pagingValue.Take,
                RefreshSeconds = refreshValue is { } shown && shown.TryGetValue(out var refreshSeconds) ? refreshSeconds : null,
            },
            ct).ConfigureAwait(false);
    }

    private static bool Matches(EscalationAlert alert, EscalationAlertListRequest req) =>
        (req.Open is not { } open || open == !string.Equals(alert.State, EscalationAlertStates.Resolved, StringComparison.Ordinal))
        && (req.PolicyId is not { } policyId || alert.PolicyId == policyId)
        && (req.SubjectKind is null || string.Equals(alert.SubjectKind, req.SubjectKind, StringComparison.Ordinal))
        && (req.SubjectName is null || string.Equals(alert.SubjectName, req.SubjectName, StringComparison.Ordinal));

    // The interval the setting gives the caller's scope; none is assumed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<StatedSetting<int>>> RefreshSeconds(CancellationToken cancellationToken)
    {
        var read = await Resolve<IEffectiveSettingsProvider>().Read<int>(SettingDefinitions.EscalationAlertsRefreshSeconds, null, null, cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var readValue) && readValue is { } stated && stated.TryGetValue(out var value) && value <= 0
            ? Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Nothing)
            : read;
    }
}
