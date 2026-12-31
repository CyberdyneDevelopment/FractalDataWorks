using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Default implementation of <see cref="IAlertActionService"/> (FDW-2420): what was done to alerts is kept in the msg tables of the Messaging store, and each kind
/// of alert is an <see cref="IAlertSource"/> that finds its alerts for the caller.
/// </summary>
/// <remarks>
/// The caller is the authentication context's: a person acts as themselves. Whether they may see an alert is the source's to say, and an alert they may not see
/// does not exist for them. Which actions an alert offers is its source's; what an action is, who may take it and whether it hides the alert is the
/// <see cref="AlertActions"/> option's, so nothing here names an action.
/// </remarks>
public sealed class AlertActionService : IAlertActionService
{
    private readonly ILogger<AlertActionService> _logger;
    private readonly AlertStore _store;
    private readonly AlertKindChoices _choices;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IUserNames _userNames;
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, IAlertSource> _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlertActionService"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="dataGateways">Resolves the data gateway when a call is made.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messaging data.</param>
    /// <param name="authContext">Supplies the caller, who is the person acting.</param>
    /// <param name="userNames">Reads the caller's user name from their account, for the rows that record who acted.</param>
    /// <param name="clock">The clock a time is judged and set on.</param>
    /// <param name="sources">Every kind of alert; each kind is named once.</param>
    /// <param name="limits">The limits a question about alerts is held to, as the messaging option's registration built them (FDW-7059).</param>
    public AlertActionService(
        ILogger<AlertActionService> logger,
        IDataGatewayProvider dataGateways,
        IMessagingConfigurationProvider messaging,
        IAuthenticationContextAccessor authContext,
        IUserNames userNames,
        TimeProvider clock,
        IEnumerable<IAlertSource> sources,
        AlertLimits limits)
    {
        _logger = logger ?? NullLogger<AlertActionService>.Instance;
        _store = new AlertStore(_logger.ForOwner<AlertStore>(), dataGateways, messaging);
        _choices = new AlertKindChoices(_store);
        _authContext = authContext;
        _userNames = userNames;
        _clock = clock;
        _sources = sources.ToDictionary(source => source.Kind, StringComparer.OrdinalIgnoreCase);
        Limits = limits;
    }

    /// <inheritdoc />
    public AlertLimits Limits { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AlertList>> List(IReadOnlyList<AlertKey> alerts, CancellationToken cancellationToken = default)
    {
        MessagingLog<AlertActionService>.TraceAlertEntry(_logger, "List");

        try
        {
            var caller = Caller("list");
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<AlertList>();

            if (alerts.Count == 0)
                return Failure.From(MessagingLog<AlertActionService>.AlertAskedWrong(_logger, "alert", "must name at least one alert"));

            if (alerts.Count > Limits.MaxAlerts)
                return Failure.From(MessagingLog<AlertActionService>.AlertAskedWrong(_logger, "alert", $"may name at most {Limits.MaxAlerts} alerts"));

            var unknown = alerts.Select(alert => alert.Kind).FirstOrDefault(kind => !_sources.ContainsKey(kind));
            if (unknown is not null)
                return Failure.From(MessagingLog<AlertActionService>.AlertKindUnknown(_logger, unknown, Kinds()));

            var now = _clock.GetUtcNow();
            var summaries = new Dictionary<(string Kind, Guid Id), AlertSummary>();
            var missing = new List<AlertKey>();

            foreach (var group in alerts.GroupBy(alert => _sources[alert.Kind].Kind, StringComparer.OrdinalIgnoreCase))
            {
                var source = _sources[group.Key];
                var found = new List<AlertSubject>();
                foreach (var id in group.Select(alert => alert.Id).Distinct())
                {
                    var subject = await source.Find(id, cancellationToken).ConfigureAwait(false);
                    if (!subject.HasSucceeded(out var subjectValue))
                        return subject.PassUp<AlertList>();

                    if (subjectValue is { } alert)
                        found.Add(alert);
                    else
                        missing.Add(new AlertKey(source.Kind, id));
                }

                var described = await Describe(source, found, callerValue, now, cancellationToken).ConfigureAwait(false);
                if (!described.HasSucceeded(out var describedValue))
                    return described.PassUp<AlertList>();

                foreach (var summary in describedValue!)
                    summaries[(source.Kind, summary.Id)] = summary;
            }

            return Result<AlertList>.Succeeded(new AlertList
            {
                Items = [.. alerts.Select(alert => (_sources[alert.Kind].Kind, alert.Id)).Distinct().Where(summaries.ContainsKey).Select(key => summaries[key])],
                Missing = missing
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<AlertActionService>.AlertUnexpected(_logger, "list", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AlertSummary>> Apply(string kind, Guid id, string action, string? choice, CancellationToken cancellationToken = default)
    {
        MessagingLog<AlertActionService>.TraceAlertEntry(_logger, "Apply");

        try
        {
            var caller = Caller("act on");
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<AlertSummary>();

            var located = await Locate(kind, id, action, cancellationToken).ConfigureAwait(false);
            if (!located.HasSucceeded(out var locatedValue))
                return located.PassUp<AlertSummary>();

            var (source, subject, option) = locatedValue;

            if (option.RequiredPermission is { } permission && !PermissionCoverage.Covers(callerValue.Permissions, permission))
                return Failure.From(MessagingLog<AlertActionService>.AlertActionForbidden(_logger, callerValue.UserId.ToString("D"), option.Name, permission));

            // Why the alert's tenant and not the right alone: the right is held in the caller's own tenant, and an alert the platform shows to every tenant is not theirs to
            // take away from everybody.
            if (option.ForEveryone && !callerValue.ActsFor(subject.TenantId))
                return Failure.From(MessagingLog<AlertActionService>.AlertActionOfAnotherTenant(_logger, callerValue.UserId.ToString("D"), option.Name, source.Kind, id.ToString("D")));

            var length = Length(option, choice);
            if (!length.HasSucceeded(out var lengthValue))
                return length.PassUp<AlertSummary>();

            var acting = await _userNames.Get(callerValue.UserId, cancellationToken).ConfigureAwait(false);
            if (!acting.HasSucceeded(out var actingValue))
                return acting.PassUp<AlertSummary>();

            var now = _clock.GetUtcNow();
            var written = await Write(source, subject, option, callerValue, actingValue!, lengthValue, now, cancellationToken).ConfigureAwait(false);
            if (!written.IsSuccess)
                return written.PassUp<AlertSummary>();

            var told = await source.Acted(id, option, cancellationToken).ConfigureAwait(false);
            if (!told.IsSuccess)
                return told.PassUp<AlertSummary>();

            return await DescribeOne(source, subject, callerValue, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<AlertActionService>.AlertUnexpected(_logger, "act on", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AlertSummary>> TakeBack(string kind, Guid id, string action, CancellationToken cancellationToken = default)
    {
        MessagingLog<AlertActionService>.TraceAlertEntry(_logger, "TakeBack");

        try
        {
            var caller = Caller("take back an action on");
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<AlertSummary>();

            var located = await Locate(kind, id, action, cancellationToken).ConfigureAwait(false);
            if (!located.HasSucceeded(out var locatedValue))
                return located.PassUp<AlertSummary>();

            var (source, subject, option) = locatedValue;

            if (option.ForEveryone)
                return Failure.From(MessagingLog<AlertActionService>.AlertActionNotYoursToTakeBack(_logger, option.Name, callerValue.UserId.ToString("D")));

            var removed = await _store.Remove(source.Kind, id, callerValue.UserId, option.Name, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess)
                return removed.PassUp<AlertSummary>();

            MessagingLog<AlertActionService>.AlertActionWithdrawn(_logger, source.Kind, id.ToString("D"), callerValue.UserId.ToString("D"), option.Name);
            return await DescribeOne(source, subject, callerValue, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(MessagingLog<AlertActionService>.AlertUnexpected(_logger, "take back an action on", ex.Message));
        }
    }

    // Finds the kind, the action and the alert, and checks that the kind offers the action: the checks Apply and TakeBack share, in the order a caller can mend.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IAlertSource Source, AlertSubject Subject, IAlertAction Action)>> Locate(string kind, Guid id, string action, CancellationToken cancellationToken)
    {
        if (!_sources.TryGetValue(kind, out var source))
            return Failure.From(MessagingLog<AlertActionService>.AlertKindUnknown(_logger, kind, Kinds()));

        var option = AlertActions.ByName(action);
        if (ReferenceEquals(option, AlertActions.NotFound))
            return Failure.From(MessagingLog<AlertActionService>.AlertActionUnknown(_logger, action, string.Join(", ", AlertActions.All().Select(a => a.Name))));

        var subject = await source.Find(id, cancellationToken).ConfigureAwait(false);
        if (!subject.HasSucceeded(out var subjectValue))
            return subject.PassUp<(IAlertSource, AlertSubject, IAlertAction)>();

        if (subjectValue is not { } alert)
            return Failure.From(MessagingLog<AlertActionService>.AlertNotFound(_logger, source.Kind, id.ToString("D")));

        // Why the alert's tenant: the company that owns the alert decides which actions its people are offered.
        var offered = await _choices.For(source, [alert.TenantId], cancellationToken).ConfigureAwait(false);
        if (!offered.HasSucceeded(out var offeredValue))
            return offered.PassUp<(IAlertSource, AlertSubject, IAlertAction)>();

        return offeredValue![alert.TenantId].Contains(option.Name, StringComparer.OrdinalIgnoreCase)
            ? Result<(IAlertSource, AlertSubject, IAlertAction)>.Succeeded((source, alert, option))
            : Failure.From(MessagingLog<AlertActionService>.AlertActionNotOffered(_logger, source.Kind, id.ToString("D"), option.Name));
    }

    // The length of time an action lasts, from the choice sent: none for an action that offers none, and a choice that is one of the action's for one that does.
    [ReturnsResultCodes(21012)]
    private Result<int?> Length(IAlertAction option, string? choice)
    {
        if (option.Choices.Count == 0)
            return string.IsNullOrWhiteSpace(choice)
                ? Result<int?>.NoValue()
                : Failure.From(MessagingLog<AlertActionService>.AlertChoiceInvalid(_logger, option.Name, $"is not taken by {option.Name}"));

        if (string.IsNullOrWhiteSpace(choice))
            return Failure.From(MessagingLog<AlertActionService>.AlertChoiceInvalid(_logger, option.Name, $"is needed; the choices are {string.Join(", ", option.Choices.Select(c => c.Name))}"));

        var picked = option.Choices.FirstOrDefault(c => string.Equals(c.Name, choice, StringComparison.OrdinalIgnoreCase));
        return picked is null
            ? Failure.From(MessagingLog<AlertActionService>.AlertChoiceInvalid(_logger, option.Name, $"{choice} is not one of {string.Join(", ", option.Choices.Select(c => c.Name))}"))
            : Result<int?>.Succeeded(picked.Minutes);
    }

    // Writes the action as the person's or as one for everyone. An action that lasts a chosen time is written again each time it is taken, so its end moves; one that
    // does not is written once and left as it was when taken again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Write(IAlertSource source, AlertSubject subject, IAlertAction option, AlertCaller caller, string userName, int? minutes, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var until = minutes is { } length ? now.AddMinutes(length) : (DateTimeOffset?)null;

        if (option.ForEveryone)
        {
            var held = await _store.FindEveryoneActions(source.Kind, [subject.Id], cancellationToken).ConfigureAwait(false);
            if (!held.HasSucceeded(out var heldValue))
                return held.PassUp();

            if (until is null && heldValue!.Any(row => Named(row.Action, option)))
                return Unchanged(source, subject, option, caller);

            var row = new AlertEveryoneActionRow { TenantId = subject.TenantId, Kind = source.Kind, AlertId = subject.Id, Action = option.Name, ActedByUserId = caller.UserId, ActedByName = userName, ActedAt = now, Until = until };
            var put = await _store.PutForEveryone(row, cancellationToken).ConfigureAwait(false);
            return Taken(put, source, subject, option, userName);
        }

        var mine = await _store.FindActions(source.Kind, [subject.Id], caller.UserId, cancellationToken).ConfigureAwait(false);
        if (!mine.HasSucceeded(out var mineValue))
            return mine.PassUp();

        if (until is null && mineValue!.Any(row => Named(row.Action, option)))
            return Unchanged(source, subject, option, caller);

        var own = new AlertActionRow { TenantId = subject.TenantId, Kind = source.Kind, AlertId = subject.Id, UserId = caller.UserId, Action = option.Name, UserName = userName, ActedAt = now, Until = until };
        return Taken(await _store.Put(own, cancellationToken).ConfigureAwait(false), source, subject, option, userName);
    }

    [ReturnsResultCodes]
    private Result Unchanged(IAlertSource source, AlertSubject subject, IAlertAction option, AlertCaller caller)
    {
        MessagingLog<AlertActionService>.AlertActionAlreadyTaken(_logger, source.Kind, subject.Id.ToString("D"), caller.UserId.ToString("D"), option.Name);
        return Result.Succeeded();
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(put))]
    private Result Taken(Result put, IAlertSource source, AlertSubject subject, IAlertAction option, string userName)
    {
        if (put.IsSuccess)
            MessagingLog<AlertActionService>.AlertActionApplied(_logger, source.Kind, subject.Id.ToString("D"), userName, option.Name);

        return put;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AlertSummary>> DescribeOne(IAlertSource source, AlertSubject subject, AlertCaller caller, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var described = await Describe(source, [subject], caller, now, cancellationToken).ConfigureAwait(false);
        return described.HasSucceeded(out var describedValue) ? Result<AlertSummary>.Succeeded(describedValue![0]) : described.PassUp<AlertSummary>();
    }

    // What the alerts allow the caller and what stands on them now. An action still in force is one with no end or an end in the future; one whose time is over no
    // longer hides the alert and is not listed, so the alert returns by itself.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<AlertSummary>>> Describe(IAlertSource source, List<AlertSubject> subjects, AlertCaller caller, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (subjects.Count == 0)
            return Result<IReadOnlyList<AlertSummary>>.Succeeded([]);

        var ids = subjects.Select(subject => subject.Id).ToList();
        var mine = await _store.FindActions(source.Kind, ids, caller.UserId, cancellationToken).ConfigureAwait(false);
        if (!mine.HasSucceeded(out var mineValue))
            return mine.PassUp<IReadOnlyList<AlertSummary>>();

        var everyone = await _store.FindEveryoneActions(source.Kind, ids, cancellationToken).ConfigureAwait(false);
        if (!everyone.HasSucceeded(out var everyoneValue))
            return everyone.PassUp<IReadOnlyList<AlertSummary>>();

        var offered = await _choices.For(source, subjects.Select(subject => subject.TenantId), cancellationToken).ConfigureAwait(false);
        if (!offered.HasSucceeded(out var offeredValue))
            return offered.PassUp<IReadOnlyList<AlertSummary>>();

        var summaries = new List<AlertSummary>();
        foreach (var subject in subjects)
        {
            var summary = Summarize(source, subject, caller, now, mineValue!.Where(row => row.AlertId == subject.Id).ToList(), everyoneValue!.Where(row => row.AlertId == subject.Id).ToList(), offeredValue![subject.TenantId]);
            if (!summary.HasSucceeded(out var summaryValue))
                return summary.PassUp<IReadOnlyList<AlertSummary>>();

            summaries.Add(summaryValue!);
        }

        return Result<IReadOnlyList<AlertSummary>>.Succeeded(summaries);
    }

    [ReturnsResultCodes(91010)]
    private Result<AlertSummary> Summarize(IAlertSource source, AlertSubject subject, AlertCaller caller, DateTimeOffset now, List<AlertActionRow> mine, List<AlertEveryoneActionRow> everyone, List<string> offeredNames)
    {
        var taken = new List<(IAlertAction Option, AlertActionTaken Fact)>();

        foreach (var row in mine.Where(row => row.Until is null || row.Until > now))
        {
            var option = Declared(row.Action, "a stored action");
            if (!option.HasSucceeded(out var optionValue))
                return option.PassUp<AlertSummary>();

            taken.Add((optionValue!, new AlertActionTaken { Action = row.Action, ForEveryone = false, At = row.ActedAt, Until = row.Until }));
        }

        foreach (var row in everyone.Where(row => row.Until is null || row.Until > now))
        {
            var option = Declared(row.Action, "a stored action");
            if (!option.HasSucceeded(out var optionValue))
                return option.PassUp<AlertSummary>();

            taken.Add((optionValue!, new AlertActionTaken { Action = row.Action, ForEveryone = true, At = row.ActedAt, ByName = caller.ActsFor(subject.TenantId) ? row.ActedByName : null, Until = row.Until }));
        }

        var hiding = taken.Where(fact => fact.Option.HidesTheAlert).ToList();
        var shown = hiding.Count == 0;

        // Why the latest end: the alert comes back when every action hiding it is over, and one with no end hides it for good.
        var returnsAt = !shown && hiding.All(fact => fact.Fact.Until is not null) ? hiding.Max(fact => fact.Fact.Until) : null;

        var offers = new List<AlertActionOffer>();
        var hiddenForEveryone = hiding.Any(fact => fact.Fact.ForEveryone);
        if (!hiddenForEveryone)
        {
            foreach (var name in offeredNames)
            {
                var option = Declared(name, source.Kind);
                if (!option.HasSucceeded(out var optionValue))
                    return option.PassUp<AlertSummary>();

                if (optionValue!.RequiredPermission is { } permission && !PermissionCoverage.Covers(caller.Permissions, permission))
                    continue;

                if (optionValue.ForEveryone && !caller.ActsFor(subject.TenantId))
                    continue;

                offers.Add(new AlertActionOffer
                {
                    Name = optionValue.Name,
                    DisplayName = optionValue.DisplayName,
                    Description = optionValue.Description,
                    ForEveryone = optionValue.ForEveryone,
                    Done = taken.Any(fact => Named(fact.Fact.Action, optionValue)),
                    NeedsChoice = optionValue.Choices.Count > 0,
                    Choices = optionValue.Choices
                });
            }
        }

        return Result<AlertSummary>.Succeeded(new AlertSummary
        {
            Kind = source.Kind,
            Id = subject.Id,
            Shown = shown,
            ReturnsAt = returnsAt,
            Taken = [.. taken.Select(fact => fact.Fact)],
            Actions = offers
        });
    }

    // An action named by a stored row or by a source must still be an option of the collection: one removed while still in use is a failure, never skipped.
    [ReturnsResultCodes(91010)]
    private Result<IAlertAction> Declared(string name, string namedBy)
    {
        var option = AlertActions.ByName(name);
        return ReferenceEquals(option, AlertActions.NotFound)
            ? Failure.From(MessagingLog<AlertActionService>.AlertActionNotDeclared(_logger, name, namedBy))
            : Result<IAlertAction>.Succeeded(option);
    }

    private static bool Named(string name, IAlertAction option) => string.Equals(name, option.Name, StringComparison.OrdinalIgnoreCase);

    private string Kinds() => string.Join(", ", _sources.Values.Select(source => source.Kind));

    [ReturnsResultCodes(51010)]
    private Result<AlertCaller> Caller(string operation)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context || !Guid.TryParse(context.UserId, out var userId))
            return Failure.From(MessagingLog<AlertActionService>.AlertCallerRequired(_logger, operation));

        return Result<AlertCaller>.Succeeded(new AlertCaller(userId, [.. context.Permissions], context.ActiveTenantId));
    }
}
