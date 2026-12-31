using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Logging;
using Microsoft.Extensions.Logging;
using CmdBuilders = Fdw.Commands.Data.Extensions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Reads and writes the two msg tables of what was done to alerts through the data gateway (FDW-2420). It decides nothing: which actions an alert offers, who may
/// take them and what a time means are the service's.
/// </summary>
internal sealed class AlertStore
{
    // The row's own name, not a store choice: see MessageService's identical constant.
    private const string MessagingServiceName = "Messaging";
    private const string ActionContainer = "AlertAction";
    private const string EveryoneActionContainer = "AlertEveryoneAction";
    private const string KindSettingContainer = "AlertKindSetting";
    private const string KindSettingActionContainer = "AlertKindSettingAction";

    private readonly ILogger<AlertStore> _logger;
    private readonly IDataGatewayProvider _dataGateways;
    private readonly IMessagingConfigurationProvider _messaging;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlertStore"/> class.
    /// </summary>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="dataGateways">Resolves the data gateway when a call is made.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messaging data.</param>
    public AlertStore(ILogger<AlertStore> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging)
    {
        _logger = logger;
        _dataGateways = dataGateways;
        _messaging = messaging;
    }

    // Why resolved here rather than injected: the gateway is scoped and the service is not, so holding one would be a captive dependency.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Reads the actions a person has taken on some alerts of one kind.</summary>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="ids">The alerts' identifiers; not more than the store takes in one condition.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The person's rows for those alerts.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AlertActionRow>>> FindActions(string kind, IReadOnlyCollection<Guid> ids, Guid userId, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<IReadOnlyList<AlertActionRow>>.Succeeded([]);

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<IReadOnlyList<AlertActionRow>>();

        var command = Query.From<AlertActionRow>(locationValue.DataStoreName, locationValue.PathName, ActionContainer)
            .Where(row => row.Kind).Equal(kind)
            .Where(row => row.UserId).Equal(userId)
            .Where(row => row.AlertId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<AlertActionRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<IReadOnlyList<AlertActionRow>>.Succeeded(found.ToList())
            : Failed<IReadOnlyList<AlertActionRow>>(rows.PassUp(), "read the actions on");
    }

    /// <summary>Reads the actions taken for everyone on some alerts of one kind.</summary>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="ids">The alerts' identifiers; not more than the store takes in one condition.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows for those alerts.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AlertEveryoneActionRow>>> FindEveryoneActions(string kind, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return Result<IReadOnlyList<AlertEveryoneActionRow>>.Succeeded([]);

        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<IReadOnlyList<AlertEveryoneActionRow>>();

        var command = Query.From<AlertEveryoneActionRow>(locationValue.DataStoreName, locationValue.PathName, EveryoneActionContainer)
            .Where(row => row.Kind).Equal(kind)
            .Where(row => row.AlertId).In(ids)
            .Build();

        var rows = await Gateway.Execute<IEnumerable<AlertEveryoneActionRow>>(command, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is { } found
            ? Result<IReadOnlyList<AlertEveryoneActionRow>>.Succeeded(found.ToList())
            : Failed<IReadOnlyList<AlertEveryoneActionRow>>(rows.PassUp(), "read the actions for everyone on");
    }

    /// <summary>Reads which of some alerts a person has taken one named action on.</summary>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="ids">The alerts' identifiers; not more than the store takes in one condition.</param>
    /// <param name="userId">The person.</param>
    /// <param name="action">The action's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The identifiers of the alerts the person has taken it on.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HashSet<Guid>>> FindAlertsActedOn(string kind, IReadOnlyCollection<Guid> ids, Guid userId, string action, CancellationToken cancellationToken)
    {
        var rows = await FindActions(kind, ids, userId, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue)
            ? Result<HashSet<Guid>>.Succeeded(rowsValue!.Where(row => string.Equals(row.Action, action, StringComparison.OrdinalIgnoreCase)).Select(row => row.AlertId).ToHashSet())
            : rows.PassUp<HashSet<Guid>>();
    }

    /// <summary>Keeps a person's action on an alert, replacing the action they already took if any.</summary>
    /// <param name="row">The action.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the row was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Put(AlertActionRow row, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var removed = await Execute(DeleteOne(row.Kind, row.AlertId, row.UserId, row.Action, locationValue), "replace the action on", row.AlertId, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed;

        return await Execute(
            CmdBuilders.Insert.Into<AlertActionRow>(ActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row),
            "act on", row.AlertId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps an action taken for everyone on an alert, replacing the one already taken if any.</summary>
    /// <param name="row">The action.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the row was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> PutForEveryone(AlertEveryoneActionRow row, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var removed = await Execute(
            CmdBuilders.Delete.From(EveryoneActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(AlertEveryoneActionRow.Kind), row.Kind).Where(nameof(AlertEveryoneActionRow.AlertId), row.AlertId).Where(nameof(AlertEveryoneActionRow.Action), row.Action).Build(),
            "replace the action for everyone on", row.AlertId, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed;

        return await Execute(
            CmdBuilders.Insert.Into<AlertEveryoneActionRow>(EveryoneActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row),
            "act for everyone on", row.AlertId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes back a person's action on an alert.</summary>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="id">The alert's identifier.</param>
    /// <param name="userId">The person.</param>
    /// <param name="action">The action's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the row is gone, also when there was none.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(string kind, Guid id, Guid userId, string action, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        return await Execute(DeleteOne(kind, id, userId, action, locationValue), "take back the action on", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes everything done to an alert, for the person and for everyone, when the alert itself is deleted.</summary>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="id">The alert's identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when every row is gone.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveAllFor(string kind, Guid id, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var personal = await Execute(
            CmdBuilders.Delete.From(ActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(AlertActionRow.Kind), kind).Where(nameof(AlertActionRow.AlertId), id).Build(),
            "delete the actions on", id, cancellationToken).ConfigureAwait(false);
        if (!personal.IsSuccess)
            return personal;

        return await Execute(
            CmdBuilders.Delete.From(EveryoneActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(AlertEveryoneActionRow.Kind), kind).Where(nameof(AlertEveryoneActionRow.AlertId), id).Build(),
            "delete the actions for everyone on", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the actions a tenant chose for each kind of alert it configured.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The chosen actions of each configured kind, in order; a kind the tenant did not configure has no entry.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Dictionary<string, List<string>>>> FindKindSettings(Guid tenantId, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<Dictionary<string, List<string>>>();

        var settingsCommand = Query.From<AlertKindSettingRow>(locationValue.DataStoreName, locationValue.PathName, KindSettingContainer)
            .Where(row => row.TenantId).Equal(tenantId)
            .Build();
        var settings = await Gateway.Execute<IEnumerable<AlertKindSettingRow>>(settingsCommand, cancellationToken).ConfigureAwait(false);
        if (!settings.HasSucceeded(out var settingsValue) || settingsValue is null)
            return Failed<Dictionary<string, List<string>>>(settings.PassUp(), "read the settings of the kinds of");

        var actionsCommand = Query.From<AlertKindSettingActionRow>(locationValue.DataStoreName, locationValue.PathName, KindSettingActionContainer)
            .Where(row => row.TenantId).Equal(tenantId)
            .Build();
        var actions = await Gateway.Execute<IEnumerable<AlertKindSettingActionRow>>(actionsCommand, cancellationToken).ConfigureAwait(false);
        if (!actions.HasSucceeded(out var actionsValue) || actionsValue is null)
            return Failed<Dictionary<string, List<string>>>(actions.PassUp(), "read the chosen actions of the kinds of");

        var chosen = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in settingsValue)
            chosen[setting.Kind] = [];

        // Why ordered here and not trusted to the query: the order is the administrator's, and a setting without a row for its kind would be read as no setting.
        foreach (var action in actionsValue.OrderBy(row => row.Ordinal))
        {
            if (chosen.TryGetValue(action.Kind, out var list))
                list.Add(action.Action);
        }

        return Result<Dictionary<string, List<string>>>.Succeeded(chosen);
    }

    /// <summary>Keeps a tenant's choice of the actions a kind of alert offers, replacing the choice it had.</summary>
    /// <param name="setting">Who chose, and when.</param>
    /// <param name="actions">The chosen actions' names, in order; none means the kind offers nothing.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the choice was written; when part of it could not be, the tenant has no choice for the kind and the kind's own list applies.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> SaveKindSetting(AlertKindSettingRow setting, IReadOnlyList<string> actions, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var removed = await RemoveKindSettingRows(setting.TenantId, setting.Kind, locationValue, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed;

        var inserted = await Execute(
            CmdBuilders.Insert.Into<AlertKindSettingRow>(KindSettingContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(setting),
            "save the setting of a kind of", setting.TenantId, cancellationToken).ConfigureAwait(false);
        if (!inserted.IsSuccess)
            return inserted;

        for (var ordinal = 0; ordinal < actions.Count; ordinal++)
        {
            var row = new AlertKindSettingActionRow { TenantId = setting.TenantId, Kind = setting.Kind, Action = actions[ordinal], Ordinal = ordinal };
            var kept = await Execute(
                CmdBuilders.Insert.Into<AlertKindSettingActionRow>(KindSettingActionContainer).DataStore(locationValue.DataStoreName).Path(locationValue.PathName).Value(row),
                "save an action of the setting of a kind of", setting.TenantId, cancellationToken).ConfigureAwait(false);
            if (!kept.IsSuccess)
            {
                // No token: a cancelled save is undone too, or half of it stays.
                var undone = await RemoveKindSettingRows(setting.TenantId, setting.Kind, locationValue, CancellationToken.None).ConfigureAwait(false);
                return undone.IsSuccess
                    ? kept
                    : Failure.Combine([kept, undone.Caused(MessagingLog<AlertStore>.AlertStoreFailed(_logger, "undo a half-saved setting of a kind of alert", undone.CurrentMessage))]);
            }
        }

        return Result.Succeeded();
    }

    /// <summary>Removes a tenant's choice for a kind of alert, so the kind's own list applies again.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="kind">The kind of alert.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the choice is gone, also when there was none.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveKindSetting(Guid tenantId, string kind, CancellationToken cancellationToken)
    {
        var location = await Location(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        return await RemoveKindSettingRows(tenantId, kind, locationValue, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RemoveKindSettingRows(Guid tenantId, string kind, (string DataStoreName, string PathName) location, CancellationToken cancellationToken)
    {
        var actions = await Execute(
            CmdBuilders.Delete.From(KindSettingActionContainer).DataStore(location.DataStoreName).Path(location.PathName)
                .Where(nameof(AlertKindSettingActionRow.TenantId), tenantId).Where(nameof(AlertKindSettingActionRow.Kind), kind).Build(),
            "delete the chosen actions of a kind of", tenantId, cancellationToken).ConfigureAwait(false);
        if (!actions.IsSuccess)
            return actions;

        return await Execute(
            CmdBuilders.Delete.From(KindSettingContainer).DataStore(location.DataStoreName).Path(location.PathName)
                .Where(nameof(AlertKindSettingRow.TenantId), tenantId).Where(nameof(AlertKindSettingRow.Kind), kind).Build(),
            "delete the setting of a kind of", tenantId, cancellationToken).ConfigureAwait(false);
    }

    private static DataGatewayCall DeleteOne(string kind, Guid id, Guid userId, string action, (string DataStoreName, string PathName) location)
        => CmdBuilders.Delete.From(ActionContainer).DataStore(location.DataStoreName).Path(location.PathName)
            .Where(nameof(AlertActionRow.Kind), kind).Where(nameof(AlertActionRow.AlertId), id).Where(nameof(AlertActionRow.UserId), userId).Where(nameof(AlertActionRow.Action), action).Build();

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Execute(DataGatewayCall command, string action, Guid id, CancellationToken cancellationToken)
    {
        var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);
        return result.HasSucceeded(out _) ? Result.Succeeded() : FailedWrite(result.PassUp(), action, id);
    }

    // Why the status is asked first: a cancel made from its code alone carries no message, and it must pass up as the cancel, never be rebuilt as a
    // failure of the store (FDW-7870, r332; the same fix as UiFeedbackStore's, 0a5e668292).
    [ReturnsResultCodes(71010)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result FailedWrite(Result result, string action, Guid id)
        => IsCancel(result) || result.Messages.Count > 0
            ? result
            : Failure.From(MessagingLog<AlertStore>.AlertStoreFailed(_logger, $"{action} alert {id:D}", "the command failed"));

    // Why a cancel exactly and not "not a failure": the reads hand these helpers a success that brought no value too, and that is the store's
    // failure, never a success (FDW-7926).
    private static bool IsCancel(Result result) => result.IsCancelled;

    [ReturnsResultCodes(71010, 91010)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result<T> Failed<T>(Result result, string action)
        => IsCancel(result) || result.Messages.Count > 0
            ? result.PassUp<T>()
            : Failure.From(MessagingLog<AlertStore>.AlertStoreFailed(_logger, $"{action} alerts", "the command failed"));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(string DataStoreName, string PathName)>> Location(CancellationToken cancellationToken)
    {
        // Record-only: dispatch uses the messaging data store and path, not the description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var messaging = await _messaging.Get(MessagingServiceName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!messaging.HasSucceeded(out var messagingValue))
            return messaging.PassUp<(string, string)>();

        if (messagingValue is null)
            return Failure.From(MessagingLog<AlertStore>.LocationNotConfigured(_logger, $"no Messaging row named '{MessagingServiceName}' exists"));

        return string.IsNullOrWhiteSpace(messagingValue.DataStoreName) || string.IsNullOrWhiteSpace(messagingValue.PathName)
            ? Failure.From(MessagingLog<AlertStore>.LocationNotConfigured(_logger, "DataStoreName or PathName is unset on the Messaging row"))
            : Result<(string, string)>.Succeeded((messagingValue.DataStoreName, messagingValue.PathName));
    }
}
