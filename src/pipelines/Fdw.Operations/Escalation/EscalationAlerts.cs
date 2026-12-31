using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Escalation;

/// <summary>
/// The alerts escalation policies walk (FDW-3863): opens one for an evaluation that fired, sends the levels of its policy as they fall due, and lets a person acknowledge or
/// resolve it. The rules of timing are <see cref="EscalationTimeline"/>; the alerts are kept by <see cref="IEscalationAlertStore"/>.
/// </summary>
/// <remarks>
/// Nothing is assumed. A policy that is missing, not enabled or without a level within its maximum is a failure naming it; a level is sent only through the notification service
/// of its policy's tenant, or one the platform shares, and with the priority the setting <see cref="SettingDefinitions.EscalationNotificationPriority"/> states, and a level that
/// cannot be sent is not recorded as sent, so the next pass sends it again.
/// </remarks>
public sealed class EscalationAlerts : IEscalationAlerts
{
    // What each change of a kept alert writes, and no other field (FDW-8698): the alert was read with the fields a plain read returns.
    private static readonly string[] LevelSets = [nameof(EscalationAlertRow.CurrentLevel), nameof(EscalationAlertRow.LevelReachedAt)];
    private static readonly string[] AcknowledgeSets =
        [nameof(EscalationAlertRow.State), nameof(EscalationAlertRow.AcknowledgedBy), nameof(EscalationAlertRow.AcknowledgedAt)];
    private static readonly string[] ResolveSets = [nameof(EscalationAlertRow.State), nameof(EscalationAlertRow.ResolvedBy), nameof(EscalationAlertRow.ResolvedAt)];

    private readonly IEscalationAlertStore _store;
    private readonly IEscalationService _policies;
    private readonly INotificationServiceProvider _notifications;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;
    private readonly ICacheChangeObserver _changes;
    private readonly TimeProvider _clock;
    private readonly ILogger<EscalationAlerts> _logger;

    internal EscalationAlerts(
        IEscalationAlertStore store,
        IEscalationService policies,
        INotificationServiceProvider notifications,
        IEffectiveSettingsProvider settings,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes,
        ICacheChangeObserver changes,
        TimeProvider clock,
        ILogger<EscalationAlerts>? logger = null)
    {
        _store = store;
        _policies = policies;
        _notifications = notifications;
        _settings = settings;
        _authContext = authContext;
        _scopes = scopes;
        _changes = changes;
        _clock = clock;
        _logger = logger ?? NullLogger<EscalationAlerts>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EscalationOpened>> Open(EscalationAlertRequest request, CancellationToken cancellationToken = default)
    {
        var policy = await PolicyWithId(request.PolicyId, cancellationToken).ConfigureAwait(false);
        if (!policy.HasSucceeded(out var policyValue) || policyValue is null)
        {
            return policy.PassUp<EscalationOpened>();
        }

        var owner = await _policies.TenantOf(request.PolicyId, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var policyTenant))
        {
            return owner.PassUp<EscalationOpened>();
        }

        if (!NotificationRuleTenancy.Hears(policyTenant, request.TenantId))
        {
            EscalationAlertLog<EscalationAlerts>.PolicyOfAnotherTenant(_logger, policyValue.Name, request.TenantId);
            return Result<EscalationOpened>.Succeeded(new EscalationOpened(EscalationOpenOutcomes.OfAnotherTenant, null));
        }

        var history = await _store.OfEvaluation(request.TenantId, request.SubjectKind, request.SubjectName, request.EvaluationName, cancellationToken).ConfigureAwait(false);
        if (!history.HasSucceeded(out var historyValue) || historyValue is null)
        {
            return history.PassUp<EscalationOpened>();
        }

        if (historyValue.FirstOrDefault(row => !string.Equals(row.State, EscalationAlertStates.Resolved, StringComparison.Ordinal)) is { } open)
        {
            EscalationAlertLog<EscalationAlerts>.AlertAlreadyOpen(_logger, request.EvaluationName, request.SubjectKind, request.SubjectName, open.Id);
            return Result<EscalationOpened>.Succeeded(new EscalationOpened(EscalationOpenOutcomes.AlreadyOpen, Of(open)));
        }

        var now = _clock.GetUtcNow();
        if (!EscalationTimeline.CooldownPassed(policyValue, historyValue.Select(row => row.ResolvedAt).Max(), now))
        {
            EscalationAlertLog<EscalationAlerts>.AlertCoolingDown(_logger, request.EvaluationName, request.SubjectKind, request.SubjectName, policyValue.Name);
            return Result<EscalationOpened>.Succeeded(new EscalationOpened(EscalationOpenOutcomes.CoolingDown, null));
        }

        return await Fire(request, policyValue, now, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> Advance(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var open = await _store.List(EscalationAlertStates.Firing, cancellationToken).ConfigureAwait(false);
        if (!open.HasSucceeded(out var openValue) || openValue is null)
        {
            return open.PassUp<int>();
        }

        var policies = await _policies.GetEnabledPolicies(cancellationToken).ConfigureAwait(false);
        if (!policies.HasSucceeded(out var policiesValue) || policiesValue is null)
        {
            return policies.PassUp<int>();
        }

        var sent = 0;
        foreach (var row in openValue)
        {
            sent += await AdvanceOne(row, policiesValue, now, cancellationToken).ConfigureAwait(false);
        }

        return Result<int>.Succeeded(sent);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EscalationAlert>> Acknowledge(Guid alertId, string acknowledgedBy, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(acknowledgedBy))
            return Failure.From(EscalationAlertLog<EscalationAlerts>.AcknowledgedByRequired(_logger, alertId));

        var found = await Reachable(alertId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } row)
        {
            return found.PassUp<EscalationAlert>();
        }

        if (!string.Equals(row.State, EscalationAlertStates.Firing, StringComparison.Ordinal))
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.AlertStateRefused(_logger, alertId, row.State, "an acknowledge"));
        }

        row.State = EscalationAlertStates.Acknowledged;
        row.AcknowledgedBy = acknowledgedBy;
        row.AcknowledgedAt = _clock.GetUtcNow();
        var saved = await Save(row, AcknowledgeSets, cancellationToken).ConfigureAwait(false);
        if (saved.HasSucceeded(out _))
        {
            EscalationAlertLog<EscalationAlerts>.AlertAcknowledged(_logger, alertId, acknowledgedBy);
        }

        return saved;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EscalationAlert>> Resolve(Guid alertId, string resolvedBy, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resolvedBy))
            return Failure.From(EscalationAlertLog<EscalationAlerts>.ResolvedByRequired(_logger, alertId));

        var found = await Reachable(alertId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } row)
        {
            return found.PassUp<EscalationAlert>();
        }

        if (string.Equals(row.State, EscalationAlertStates.Resolved, StringComparison.Ordinal))
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.AlertStateRefused(_logger, alertId, row.State, "a resolve"));
        }

        row.State = EscalationAlertStates.Resolved;
        row.ResolvedBy = resolvedBy;
        row.ResolvedAt = _clock.GetUtcNow();
        var saved = await Save(row, ResolveSets, cancellationToken).ConfigureAwait(false);
        if (saved.HasSucceeded(out _))
        {
            EscalationAlertLog<EscalationAlerts>.AlertResolved(_logger, alertId, resolvedBy);
        }

        return saved;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EscalationAlert>>> List(string? state = null, CancellationToken cancellationToken = default)
    {
        if (state is not null && !States.Contains(state, StringComparer.Ordinal))
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.StateUnknown(_logger, state));
        }

        var listed = await _store.List(state, cancellationToken).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is null)
        {
            return listed.PassUp<IReadOnlyList<EscalationAlert>>();
        }

        var reach = await _scopes.ToReachRows(_authContext.Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
        {
            return reach.PassUp<IReadOnlyList<EscalationAlert>>();
        }

        var scope = reachValue!;
        return Result<IReadOnlyList<EscalationAlert>>.Succeeded([.. listedValue.Where(row => scope.Reaches(row.TenantId)).Select(Of)]);
    }

    private static readonly string[] States = [EscalationAlertStates.Firing, EscalationAlertStates.Acknowledged, EscalationAlertStates.Resolved];

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EscalationOpened>> Fire(EscalationAlertRequest request, IEscalationPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = new EscalationAlertRow
        {
            TenantId = request.TenantId,
            SubjectKind = request.SubjectKind,
            SubjectName = request.SubjectName,
            EvaluationName = request.EvaluationName,
            PolicyId = request.PolicyId,
            State = EscalationAlertStates.Firing,
            CurrentLevel = 0,
            LevelReachedAt = now,
            FiredAt = now,
            Subject = request.Subject,
            Message = request.Message,
        };
        var added = await _store.Add(row, cancellationToken).ConfigureAwait(false);
        if (!added.IsSuccess)
        {
            return added.PassUp<EscalationOpened>();
        }

        EscalationAlertLog<EscalationAlerts>.AlertOpened(_logger, row.Id, request.EvaluationName, request.SubjectKind, request.SubjectName, policy.Name);
        return Result<EscalationOpened>.Succeeded(new EscalationOpened(EscalationOpenOutcomes.Opened, Of(row)));
    }

    // The list is this host's cached copy, right as of its last look at what other hosts published. A policy another host wrote since is not in it, so an Id
    // not found looks at the published changes and reads once more before it is answered as not found (FDW-8238). A rule refers to its Alert policy by Id (FDW-9493).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEscalationPolicy>> PolicyWithId(Guid id, CancellationToken cancellationToken)
    {
        var all = await _policies.GetAllPolicies(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is null)
        {
            return all.PassUp<IEscalationPolicy>();
        }

        if (allValue.Any(candidate => candidate.Id == id))
        {
            return Usable(allValue, id);
        }

        // A look that could not read the published changes is passed up with its own failure: re-reading the same stale list would answer "not found"
        // where the truth is "could not tell" (FDW-8238, review).
        var changed = await _changes.Observe(cancellationToken).ConfigureAwait(false);
        if (!changed.HasSucceeded(out var changedValue))
        {
            return changed.PassUp<IEscalationPolicy>();
        }

        EscalationAlertLog<EscalationAlerts>.PolicyLookedForAgain(_logger, id, changedValue!.Count);
        var again = await _policies.GetAllPolicies(cancellationToken).ConfigureAwait(false);
        return !again.HasSucceeded(out var againValue) || againValue is null ? again.PassUp<IEscalationPolicy>() : Usable(againValue, id);
    }

    [ReturnsResultCodes(21007, 21009, 31005)]
    private Result<IEscalationPolicy> Usable(IReadOnlyList<IEscalationPolicy> policies, Guid id)
    {
        if (policies.FirstOrDefault(candidate => candidate.Id == id) is not { } policy)
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.PolicyNotFound(_logger, id));
        }

        if (!policy.IsEnabled)
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.PolicyNotEnabled(_logger, policy.Name));
        }

        return EscalationTimeline.Next(policy, 0) is null
            ? Failure.From(EscalationAlertLog<EscalationAlerts>.PolicyHasNoLevel(_logger, policy.Name))
            : Result<IEscalationPolicy>.Succeeded(policy);
    }

    // Sends every level of the alert that has fallen due. A level that cannot be sent, or whose sending cannot be recorded, stops the alert for this pass; the next pass tries again.
    private async Task<int> AdvanceOne(EscalationAlertRow row, IReadOnlyList<IEscalationPolicy> policies, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var found = Usable(policies, row.PolicyId);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } policy)
        {
            // A pass has no caller, and one alert whose policy cannot be used must not stop the others. Usable has logged the reason.
            found.LogAndEnd(reason => reason);
            return 0;
        }

        var count = 0;
        while (EscalationTimeline.Due(policy, row.CurrentLevel, row.LevelReachedAt, now) is { } step)
        {
            if (!(await Send(row, policy, step, cancellationToken).ConfigureAwait(false)).IsSuccess)
            {
                return count;
            }

            row.CurrentLevel = step.Level;
            row.LevelReachedAt = now;
            if (!(await _store.Update(row, LevelSets, cancellationToken).ConfigureAwait(false)).IsSuccess)
            {
                return count;
            }

            count++;
        }

        return count;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Send(EscalationAlertRow row, IEscalationPolicy policy, EscalationStep step, CancellationToken cancellationToken)
    {
        var level = step.Definition;
        var priority = await _settings.Read<string>(SettingDefinitions.EscalationNotificationPriority, row.TenantId, null, cancellationToken).ConfigureAwait(false);
        if (!priority.HasSucceeded(out var priorityValue) || priorityValue is not { } priorityStated)
        {
            return priority.PassUp();
        }

        if (!priorityStated.TryGetValue(out var priorityName) || ReferenceEquals(NotificationPriorities.ByName(priorityName), NotificationPriorities.NotFound))
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.PrioritySettingMissing(_logger, row.Id, step.Level, SettingDefinitions.EscalationNotificationPriority, priorityName));
        }

        var channel = await Channel(row, policy, level.NotificationChannel, cancellationToken).ConfigureAwait(false);
        if (channel.IsCancelled)
        {
            return channel.PassUp();
        }

        if (!channel.HasSucceeded(out var channelValue))
        {
            return channel.Caused(EscalationAlertLog<EscalationAlerts>.LevelNotSent(_logger, row.Id, step.Level, policy.Name, level.NotificationChannel, channel.CurrentMessage)).PassUp();
        }

        if (channelValue is not INotificationService service)
        {
            return Failure.From(EscalationAlertLog<EscalationAlerts>.LevelNotSent(_logger, row.Id, step.Level, policy.Name, level.NotificationChannel, "it is not a notification service"));
        }

        var sent = await service.Send(
            new NotificationRequest(
                service.ServiceType, [.. level.Recipients.Select(recipient => recipient.Recipient)], EscalationMessage.SubjectOf(row, step.Level), EscalationMessage.BodyOf(row, level, policy.Name),
                NotificationPriorities.ByName(priorityName),
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["AlertId"] = row.Id, ["Policy"] = policy.Name, ["Level"] = step.Level, ["Evaluation"] = row.EvaluationName }),
            cancellationToken).ConfigureAwait(false);
        if (sent.IsCancelled)
        {
            return sent.WithoutValue();
        }

        if (sent.IsFailure)
        {
            return sent.Caused(EscalationAlertLog<EscalationAlerts>.LevelNotSent(_logger, row.Id, step.Level, policy.Name, level.NotificationChannel, sent.CurrentMessage)).PassUp();
        }

        EscalationAlertLog<EscalationAlerts>.LevelSent(_logger, row.Id, step.Level, policy.Name, level.NotificationChannel);
        return Result.Succeeded();
    }

    // The channel of a name within the policy's own tenant. The pass acts as the system, which reads the channels of every tenant. An alert that was opened on a policy of
    // another tenant, before such a policy declined, sends nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IPlatformNotification>> Channel(EscalationAlertRow row, IEscalationPolicy policy, string name, CancellationToken cancellationToken)
    {
        var owner = await _policies.TenantOf(row.PolicyId, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var tenant))
        {
            return owner.PassUp<IPlatformNotification>();
        }

        return !NotificationRuleTenancy.Hears(tenant, row.TenantId)
            ? Failure.From(EscalationAlertLog<EscalationAlerts>.PolicyOfAnotherTenant(_logger, policy.Name, row.TenantId))
            : await _notifications.GetInTenant(name, tenant, cancellationToken).ConfigureAwait(false);
    }

    // The alert, when the caller's tenant reaches it; an alert of another tenant answers as one that does not exist.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EscalationAlertRow>> Reachable(Guid alertId, CancellationToken cancellationToken)
    {
        var found = await _store.Find(alertId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<EscalationAlertRow>();
        }

        var reach = await _scopes.ToReachRows(_authContext.Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
        {
            return reach.PassUp<EscalationAlertRow>();
        }

        return foundValue is { } row && reachValue!.Reaches(row.TenantId)
            ? Result<EscalationAlertRow>.Succeeded(row)
            : Failure.From(EscalationAlertLog<EscalationAlerts>.AlertNotFound(_logger, alertId));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EscalationAlert>> Save(EscalationAlertRow row, IReadOnlyList<string> sets, CancellationToken cancellationToken)
    {
        var saved = await _store.Update(row, sets, cancellationToken).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<EscalationAlert>() : Result<EscalationAlert>.Succeeded(Of(row));
    }

    private static EscalationAlert Of(EscalationAlertRow row) => new(
        row.Id, row.TenantId, row.SubjectKind, row.SubjectName, row.EvaluationName, row.PolicyId, row.State, row.CurrentLevel, row.LevelReachedAt, row.FiredAt,
        row.AcknowledgedBy, row.AcknowledgedAt, row.ResolvedBy, row.ResolvedAt, row.Subject, row.Message);
}
