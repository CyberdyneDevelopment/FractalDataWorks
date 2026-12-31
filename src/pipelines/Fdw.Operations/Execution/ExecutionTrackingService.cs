using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Execution;

/// <summary>
/// Service for tracking execution of workflows, jobs, and other hierarchical items.
/// Uses DataGateway to persist to the ops schema.
/// </summary>
public sealed partial class ExecutionTrackingService : IExecutionTracker, IExecutionItemTransactions
{
    private const string PathName = "ops";
    private const string ContainerNameExecutionItem = "ExecutionItem";
    private const string ContainerNameExecutionEvent = "ExecutionEvent";

    // The sequence number of an item's first event: the definition of the first, not a stand-in for a number that could not be read.
    private const int FirstSequenceNumber = 1;

    // What a state change writes, and what a close writes before it moves the state. Why only these (FDW-8698): the item was read with the fields a plain
    // read returns, so a field typed to be withheld (a TenantId typed Metadata, a ResultMessage typed Descriptive) holds its default on it, and writing the
    // whole item back set every one of them to that default on each state change.
    private static readonly string[] TransitionSets =
        [nameof(ExecutionItem.State), nameof(ExecutionItem.StartedAt), nameof(ExecutionItem.CompletedAt), nameof(ExecutionItem.DurationMs)];

    private static readonly string[] ResultSets = [nameof(ExecutionItem.ResultCode), nameof(ExecutionItem.ResultMessage)];

    // What a close of a held item writes in its one update (FDW-9639): the state and its times, and the result.
    private static readonly string[] CloseSets = [.. TransitionSets, .. ResultSets];

    private readonly IDataGatewayProvider _dataGateways;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    // The gateway of the host's own services: the store is the host's, and every read and change below is held to the caller's
    // tenants first, so a person is served when the store is only declared (FDW-10431).
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);
    private readonly ILogger<ExecutionTrackingService> _logger;
    private readonly string? _dataStoreName;
    private readonly INotificationServiceProvider? _notificationProvider;
    private readonly INotificationRuleConfigurationProvider? _notificationRuleProvider;
    private readonly int? _latestRunsChunkSize;
    private readonly int _eventAttempts;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExecutionTrackingService"/> class.
    /// </summary>
    /// <param name="dataGateways">The data gateway for persistence.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    /// <param name="authContext">Supplies the caller, whose reach scopes every read and control.</param>
    /// <param name="scopes">Says which tenants' items the caller reads and changes.</param>
    /// <param name="dataStoreName">
    /// The store the tracker reads and writes, or null when the host has not named one. Null is
    /// accepted rather than rejected here because every host registers the Operations option as part
    /// of the platform bootstrap, including hosts that never track an execution; refusing construction
    /// would stop those hosts booting. Each operation reports it instead.
    /// </param>
    /// <param name="eventAttempts">
    /// How many times a batch of events is written before it is refused when other writers take its numbers first (FDW-9639), and how many times a unit the
    /// store ends as a deadlock victim is written: the Operations option's
    /// declared <c>ExecutionEventAttempts</c>, resolved at registration as a whole number of at least 1.
    /// </param>
    /// <param name="notificationProvider">Optional notification service provider. When null, notification emission is skipped.</param>
    /// <param name="notificationRuleProvider">Optional notification rule configuration provider. When null, notification emission is skipped.</param>
    /// <param name="latestRunsChunkSize">
    /// How many pipeline names <see cref="GetLatestRuns"/> reads in one piece (<c>OperationsServiceTypes.LatestRunsChunkSize</c>), or null when the host did not state it;
    /// <see cref="GetLatestRuns"/> then reports that and reads nothing. Null is accepted here for the reason <paramref name="dataStoreName"/> is.
    /// </param>
    public ExecutionTrackingService(
        IDataGatewayProvider dataGateways,
        ILoggerFactory loggerFactory,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes,
        string? dataStoreName,
        int eventAttempts,
        INotificationServiceProvider? notificationProvider = null,
        INotificationRuleConfigurationProvider? notificationRuleProvider = null,
        int? latestRunsChunkSize = null)
    {
        _dataGateways = dataGateways;
        _logger = loggerFactory?.CreateLogger<ExecutionTrackingService>()
            ?? throw new ArgumentNullException(nameof(loggerFactory));
        _authContext = authContext;
        _scopes = scopes;
        _dataStoreName = dataStoreName;
        _notificationProvider = notificationProvider;
        _notificationRuleProvider = notificationRuleProvider;
        _latestRunsChunkSize = latestRunsChunkSize;
        _eventAttempts = eventAttempts;
    }

    /// <summary>
    /// Whether the host named the store this tracker reads and writes.
    /// </summary>
    private bool StoreIsNamed => !string.IsNullOrWhiteSpace(_dataStoreName);

    /// <summary>
    /// Builds a target in the host's operational store.
    /// </summary>
    /// <remarks>
    /// Every public entry point checks <see cref="StoreIsNamed"/> and returns a failure before
    /// reaching here, which is what makes the suppression sound rather than hopeful.
    /// </remarks>
    private DataStoreTarget TargetFor(string container) => new(_dataStoreName!, PathName, container);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IExecutionItem>> CreateItem(
        IExecutionItemType itemType,
        string name,
        Guid? tenantId,
        Guid? subjectId,
        DateTimeOffset? dueAt,
        Guid? parentId = null,
        string? correlationId = null,
        string? triggerSource = null,
        IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        if (string.IsNullOrWhiteSpace(name))
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionItemNameRequired(_logger));
        }

        // The item type says whether it executes a configuration (FDW-9505): a type whose kind takes a subject states it, and one whose kind takes none
        // states none. Nothing is assumed for a subject that is missing, and the empty Id is no subject.
        if (itemType.SubjectKind.TakesSubject && (subjectId is not { } subject || subject == Guid.Empty))
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionSubjectNotStated(_logger, name, itemType.Name, itemType.SubjectKind.Name));
        if (!itemType.SubjectKind.TakesSubject && subjectId is { } stated)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionSubjectNotTaken(_logger, name, itemType.Name, stated));

        var parentValidation = await ValidateParent(itemType, name, parentId, cancellationToken).ConfigureAwait(false);
        if (!parentValidation.HasSucceeded(out var parentValidationValue))
        {
            return parentValidation.PassUp<IExecutionItem>();
        }

        var (rootId, parentTenantId, rootsOwnTree) = parentValidationValue;

        var tenantResult = await ResolveTenant(name, tenantId, parentId, parentTenantId, cancellationToken).ConfigureAwait(false);
        if (!tenantResult.HasSucceeded(out var tenant))
        {
            return tenantResult.PassUp<IExecutionItem>();
        }

        var poco = ExecutionItemRecord.CreatePoco(itemType, name, parentId, rootId, tenant, subjectId, dueAt, correlationId, triggerSource, parameters);

        // A parentless item, or the child of an item that hands its work on (a run a schedule's fire started, FDW-9505), is the root of its own tree.
        if (!parentId.HasValue || rootsOwnTree)
        {
            poco.RootExecutionItemId = poco.Id;
        }

        // Why one transaction: an item is never stored without its Created event, which the insert of the event refused alone once left out.
        var written = await WriteWithEvents(
            poco.Id,
            FirstSequenceNumber,
            first => [ExecutionEventRecord.CreatePoco(poco.Id, first, CreatedEvent, null, poco.State, $"Execution item '{name}' created", null, triggerSource)],
            (unit, token) => InsertItem(unit, poco, token),
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<IExecutionItem>();

        OperationsLog<ExecutionTrackingService>.ExecutionItemCreated(_logger, poco.Id, name, itemType.Name);

        return Result<IExecutionItem>.Succeeded(new ExecutionItemRecord(poco));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> TransitionState(
        Guid executionItemId,
        IExecutionStateType newState,
        string? message = null,
        string? actor = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        // Why the read's own failure is passed up (FDW-7989): a store that could not be read is not an item that is not there.
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (itemResult.IsCancelled)
        {
            return itemResult.WithoutValue();
        }

        if (!itemResult.HasSucceeded(out var itemResultValue))
        {
            return itemResult.PassUp();
        }

        var item = itemResultValue!;
        var currentState = ExecutionStateTypes.ByName(item.State);

        var validationResult = ValidateStateTransition(executionItemId, currentState, newState);
        if (!validationResult.IsSuccess)
        {
            return validationResult;
        }

        item.State = newState.Name;
        ApplyTimingFields(item, newState);

        var moved = await MoveRead(item, currentState, TransitionSets, message, actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
            return moved;

        OperationsLog<ExecutionTrackingService>.StateTransitionRecorded(_logger, executionItemId, currentState.Name, newState.Name);

        return Result.Succeeded();
    }

    // A change of an item read by its Id with its StateChange event, in one transaction (as a held item's move): the update changes the item only while it is
    // still in the state it was read in, and the event takes the number after the newest, read once, written again after the newest when another writer took
    // it. Why: read, number, update and insert were four separate calls, so a writer between them moved the item from under the change, and an insert
    // refused for a taken number left the state changed without its event.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MoveRead(
        ExecutionItem item, IExecutionStateType read, IReadOnlyList<string> sets, string? message, string? actor, CancellationToken cancellationToken)
    {
        var written = await WriteWithEvents(
            item.Id,
            null,
            first => [ExecutionEventRecord.CreatePoco(item.Id, first, StateChangeEvent, read.Name, item.State, message, null, actor)],
            (unit, token) => ChangeState(unit, item, read, sets, token),
            cancellationToken).ConfigureAwait(false);
        return written.IsSuccess ? Result.Succeeded() : written.PassUp();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IExecutionEvent>> RecordEvent(
        Guid executionItemId,
        string eventType,
        string? message = null,
        IReadOnlyDictionary<string, object?>? data = null,
        string? actor = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        // The item must be one the caller may change; a read that failed is passed up as it failed (FDW-7989).
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (itemResult.IsCancelled)
        {
            return itemResult.PassUp<IExecutionEvent>();
        }

        if (!itemResult.HasSucceeded(out _))
        {
            return itemResult.PassUp<IExecutionEvent>();
        }

        // Why through the held write: the number read and the insert were two calls, and an insert refused for a number another writer took between them
        // failed the event; it is now written again after the newest number.
        ExecutionEvent? eventPoco = null;
        var written = await WriteWithEvents(
            executionItemId,
            null,
            first => [eventPoco = ExecutionEventRecord.CreatePoco(executionItemId, first, eventType, null, null, message, data, actor)],
            null,
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<IExecutionEvent>();

        OperationsLog<ExecutionTrackingService>.EventRecorded(_logger, executionItemId, eventType);

        return Result<IExecutionEvent>.Succeeded(new ExecutionEventRecord(eventPoco!));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Complete(
        Guid executionItemId,
        bool success,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        return await CloseItem(
            executionItemId, success ? ExecutionStateTypes.Completed : ExecutionStateTypes.Failed, success, resultCode, resultMessage, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Close(
        Guid executionItemId,
        IExecutionStateType finalState,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        // Why the state says whether the end was a success (FDW-9505): a fire closed Completed is a success, and the notification rules hear it as one.
        return finalState.IsTerminal
            ? await CloseItem(executionItemId, finalState, finalState.IsSuccess, resultCode, resultMessage, cancellationToken).ConfigureAwait(false)
            : Failure.From(OperationsLog<ExecutionTrackingService>.StateIsNotTerminal(_logger, executionItemId, finalState.Name));
    }

    // Ends the item in the given terminal state: stores its result, moves its state and tells the notification rules, for the root item only.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CloseItem(
        Guid executionItemId,
        IExecutionStateType targetState,
        bool success,
        string? resultCode,
        string? resultMessage,
        CancellationToken cancellationToken)
    {
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (itemResult.IsCancelled)
        {
            return itemResult.WithoutValue();
        }

        if (!itemResult.HasSucceeded(out var itemResultValue))
        {
            return itemResult.PassUp();
        }

        var item = itemResultValue!;

        // Why nothing is written to an item that has already ended (FDW-6986): its result is the first end's. Writing the code and the message before the transition is refused would leave a state
        // that says one thing and a reason that says another, and a run's second end (a run cut off after the recovery of half-done runs closed it) must not do that.
        var ended = ExecutionStateTypes.ByName(item.State);
        if (ended.IsTerminal)
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionItemAlreadyCompleted(_logger, executionItemId, ended.Name));
        }

        var validationResult = ValidateStateTransition(executionItemId, ended, targetState);
        if (!validationResult.IsSuccess)
            return validationResult;

        // Why one update of the result and the state, from the one read: the close read the item again to move its state, and wrote the result apart from it.
        item.ResultCode = resultCode;
        item.ResultMessage = resultMessage;
        item.State = targetState.Name;
        ApplyTimingFields(item, targetState);

        var moved = await MoveRead(item, ended, CloseSets, resultMessage, null, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
            return moved;

        OperationsLog<ExecutionTrackingService>.StateTransitionRecorded(_logger, executionItemId, ended.Name, targetState.Name);

        if (success)
        {
            OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedSuccess(_logger, executionItemId);
        }
        else
        {
            OperationsLog<ExecutionTrackingService>.ExecutionItemCompletedFailure(_logger, executionItemId, resultCode);
        }

        await EmitTerminalNotifications(item, targetState, success, cancellationToken).ConfigureAwait(false);

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IExecutionItem>> GetItem(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        // Why the failure is passed up as it is (FDW-8038): a read that failed says so, and only a read that found no item the caller reaches says not found.
        var scope = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue))
            return scope.PassUp<IExecutionItem>();

        var result = await GetItemInternal(executionItemId, scopeValue!, cancellationToken).ConfigureAwait(false);
        return !result.HasSucceeded(out var resultValue) || resultValue is not { } item
            ? result.PassUp<IExecutionItem>()
            : Result<IExecutionItem>.Succeeded(new ExecutionItemRecord(item));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IExecutionEvent>>> GetEvents(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        // Why the item is read first: events carry no tenant of their own; they are the item's, so an
        // item the caller does not reach has no events for them -- the same answer as an unknown id.
        // A read that failed is not such an item, so its failure is passed up (FDW-7989).
        // The reach that could not be worked out is not a missing item either.
        var scope = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue))
            return scope.PassUp<IReadOnlyList<IExecutionEvent>>();

        var itemResult = await GetItemInternal(executionItemId, scopeValue!, cancellationToken).ConfigureAwait(false);
        if (itemResult.IsCancelled)
            return itemResult.PassUp<IReadOnlyList<IExecutionEvent>>();

        if (!itemResult.HasSucceeded(out _))
        {
            return FailureCategory.IsMissing(itemResult)
                ? Result<IReadOnlyList<IExecutionEvent>>.Succeeded(new List<IExecutionEvent>())
                : itemResult.PassUp<IReadOnlyList<IExecutionEvent>>();
        }

        var queryCommand = new QueryCommand<ExecutionEvent>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = "ExecutionItemId",
                    Operator = FilterOperators.ByName("Equal"),
                    Value = executionItemId
                }
            },
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField
                    {
                        PropertyName = "SequenceNumber",
                        Direction = SortDirections.Ascending
                    }
                ]
            }
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionEvent>>(
            queryCommand, TargetFor(ContainerNameExecutionEvent), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
        {
            return result.PassUp<IReadOnlyList<IExecutionEvent>>();
        }

        var events = resultValue?.Select(e => (IExecutionEvent)new ExecutionEventRecord(e)).ToList()
            ?? [];

        return Result<IReadOnlyList<IExecutionEvent>>.Succeeded(events);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IExecutionItem>>> GetChildren(
        Guid parentId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IReadOnlyList<IExecutionItem>>();

        var scope = reachValue!;
        if (scope.ReachesNothing)
            return Result<IReadOnlyList<IExecutionItem>>.Succeeded(new List<IExecutionItem>());

        var queryCommand = new QueryCommand<ExecutionItem>
        {
            Filter = Scoped(new FilterCondition
            {
                PropertyName = "ParentExecutionItemId",
                Operator = FilterOperators.ByName("Equal"),
                Value = parentId
            }, scope),
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField
                    {
                        PropertyName = "CreatedAt",
                        Direction = SortDirections.Ascending
                    }
                ]
            }
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionItem>>(
            queryCommand, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
        {
            return result.PassUp<IReadOnlyList<IExecutionItem>>();
        }

        var items = resultValue?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        return Result<IReadOnlyList<IExecutionItem>>.Succeeded(items);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IExecutionItem>>> GetItems(
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IReadOnlyList<IExecutionItem>>();

        var scope = reachValue!;
        if (scope.ReachesNothing)
            return Result<IReadOnlyList<IExecutionItem>>.Succeeded(new List<IExecutionItem>());

        var queryCommand = new QueryCommand<ExecutionItem>
        {
            Filter = Scoped(new FilterCondition
            {
                PropertyName = "CorrelationId",
                Operator = FilterOperators.ByName("Equal"),
                Value = correlationId
            }, scope),
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField
                    {
                        PropertyName = "CreatedAt",
                        Direction = SortDirections.Ascending
                    }
                ]
            }
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionItem>>(
            queryCommand, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
        {
            return result.PassUp<IReadOnlyList<IExecutionItem>>();
        }

        var items = resultValue?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        if (items.Count == 0)
        {
            OperationsLog<ExecutionTrackingService>.CorrelationIdNotFound(_logger, correlationId);
        }
        else
        {
            OperationsLog<ExecutionTrackingService>.CorrelationIdFound(_logger, correlationId, items.Count);
        }

        return Result<IReadOnlyList<IExecutionItem>>.Succeeded(items);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IPagedResponse<IExecutionItem>>> ListExecutions(
        int page = 1,
        int pageSize = 50,
        IExecutionItemType? itemType = null,
        IExecutionStateType? state = null,
        string? correlationId = null,
        Guid? rootId = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IPagedResponse<IExecutionItem>>();

        var scope = reachValue!;
        if (scope.ReachesNothing)
        {
            return Result<IPagedResponse<IExecutionItem>>.Succeeded(new PagedResponse<IExecutionItem>(new List<IExecutionItem>(), page, pageSize, 0));
        }

        var filter = BuildListFilter(itemType, state, correlationId, rootId, scope);

        var queryCommand = new QueryCommand<ExecutionItem>
        {
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField
                    {
                        PropertyName = "CreatedAt",
                        Direction = SortDirections.Descending
                    }
                ]
            },
            Paging = new PagingExpression
            {
                Skip = (page - 1) * pageSize,
                Take = pageSize
            },
            Filter = filter
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionItem>>(
            queryCommand, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<IPagedResponse<IExecutionItem>>();

        var items = resultValue?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        var totalEstimate = items.Count < pageSize
            ? (long)((page - 1) * pageSize + items.Count)
            : (long)((page + 1) * pageSize);

        var paged = new PagedResponse<IExecutionItem>(items, page, pageSize, totalEstimate);
        return Result<IPagedResponse<IExecutionItem>>.Succeeded(paged);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, IExecutionItem>>> GetLatestRuns(
        IReadOnlyCollection<string> pipelineNames,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));
        if (_latestRunsChunkSize is not { } chunkSize)
            return Failure.From(OperationsLog<ExecutionTrackingService>.LatestRunsChunkSizeNotStated(_logger));
        if (pipelineNames.Any(string.IsNullOrWhiteSpace))
            return Failure.From(OperationsLog<ExecutionTrackingService>.LatestRunsNameBlank(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IReadOnlyDictionary<string, IExecutionItem>>();

        var scope = reachValue!;
        var names = pipelineNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (scope.ReachesNothing || names.Count == 0)
            return Result<IReadOnlyDictionary<string, IExecutionItem>>.Succeeded(new Dictionary<string, IExecutionItem>(StringComparer.OrdinalIgnoreCase));

        var ids = await new LatestPipelineRunReader(Gateway, _dataStoreName!, chunkSize, _logger)
            .LatestIds(names, scope, cancellationToken).ConfigureAwait(false);
        if (!ids.HasSucceeded(out var idsValue))
            return ids.PassUp<IReadOnlyDictionary<string, IExecutionItem>>();

        var items = await ReadItemsById(idsValue!.Values.ToList(), scope, chunkSize, cancellationToken).ConfigureAwait(false);
        if (!items.HasSucceeded(out var itemsValue))
            return items.PassUp<IReadOnlyDictionary<string, IExecutionItem>>();

        // A run row whose item the caller cannot read (purged, or another tenant's) leaves its pipeline without a run: "none", not a failure.
        var latest = new Dictionary<string, IExecutionItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (idsValue.TryGetValue(name, out var id) && itemsValue!.TryGetValue(id, out var item))
                latest[name] = item;
        }

        OperationsLog<ExecutionTrackingService>.LatestRunsRead(_logger, latest.Count, names.Count, (names.Count + chunkSize - 1) / chunkSize, chunkSize);
        return Result<IReadOnlyDictionary<string, IExecutionItem>>.Succeeded(latest);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IExecutionItem>>> Running(
        IExecutionItemType itemType,
        Guid? subjectId,
        CancellationToken cancellationToken = default)
        => ReadSubject(nameof(Running), itemType, subjectId, [Condition(nameof(ExecutionItem.CompletedAt), "IsNull", null)],
            nameof(ExecutionItem.CreatedAt), null, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IExecutionItem>>> NewestEnded(
        IExecutionItemType itemType,
        Guid subjectId,
        int count,
        CancellationToken cancellationToken = default)
    {
        if (count < 1)
            return Task.FromResult<Result<IReadOnlyList<IExecutionItem>>>(
                Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionReadCountInvalid(_logger, itemType.Name, count)));

        return ReadSubject(nameof(NewestEnded), itemType, subjectId, [Condition(nameof(ExecutionItem.CompletedAt), "IsNotNull", null)],
            nameof(ExecutionItem.CompletedAt), count, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ExecutionItemFound>> Last(
        IExecutionItemType itemType,
        Guid subjectId,
        CancellationToken cancellationToken = default)
    {
        var read = await ReadSubject(nameof(Last), itemType, subjectId, [], nameof(ExecutionItem.CreatedAt), 1, cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var readValue)
            ? Result<ExecutionItemFound>.Succeeded(new ExecutionItemFound(readValue!))
            : read.PassUp<ExecutionItemFound>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IExecutionItem>>> EndedBetween(
        IExecutionItemType itemType,
        Guid? subjectId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        if (from >= to)
            return Task.FromResult<Result<IReadOnlyList<IExecutionItem>>>(
                Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionWindowInvalid(_logger, itemType.Name, from, to)));

        return ReadSubject(nameof(EndedBetween), itemType, subjectId,
            [Condition(nameof(ExecutionItem.CompletedAt), "GreaterThanOrEqual", from), Condition(nameof(ExecutionItem.CompletedAt), "LessThan", to)],
            nameof(ExecutionItem.CompletedAt), null, cancellationToken);
    }

    // One read of the items of a type (and a subject, when stated) within the caller's tenants, newest first by the field given (FDW-9505). Served by
    // IX_ops_ExecutionItem_Subject; the four subject reads differ only in their terms, their ordering and how many they take.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IExecutionItem>>> ReadSubject(
        string read,
        IExecutionItemType itemType,
        Guid? subjectId,
        IReadOnlyList<FilterCondition> terms,
        string newestBy,
        int? take,
        CancellationToken cancellationToken)
    {
        if (!StoreIsNamed)
            return Failure.From(OperationsLog<ExecutionTrackingService>.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IReadOnlyList<IExecutionItem>>();

        var scope = reachValue!;
        if (scope.ReachesNothing)
        {
            OperationsLog<ExecutionTrackingService>.ExecutionItemsRead(_logger, read, itemType.Name, subjectId, 0);
            return Result<IReadOnlyList<IExecutionItem>>.Succeeded([]);
        }

        List<FilterCondition> conditions = [Condition(nameof(ExecutionItem.ItemType), "Equal", itemType.Name), .. terms];
        if (subjectId is { } subject)
            conditions.Add(Condition(nameof(ExecutionItem.SubjectId), "Equal", subject));
        if (scope.TenantTerm() is { } tenant)
            conditions.Add(tenant);

        var query = new QueryCommand<ExecutionItem>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = conditions.Cast<IFilterNode>().ToList() }
            },
            Ordering = new OrderingExpression
            {
                OrderedFields = [new OrderedField { PropertyName = newestBy, Direction = SortDirections.Descending }]
            },
            Paging = take is { } most ? new PagingExpression { Skip = 0, Take = most } : null
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionItem>>(
            query, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            return result.PassUp<IReadOnlyList<IExecutionItem>>();

        IReadOnlyList<IExecutionItem> items = [.. resultValue.Select(row => (IExecutionItem)new ExecutionItemRecord(row))];
        OperationsLog<ExecutionTrackingService>.ExecutionItemsRead(_logger, read, itemType.Name, subjectId, items.Count);
        return Result<IReadOnlyList<IExecutionItem>>.Succeeded(items);
    }

    private static FilterCondition Condition(string property, string filterOperator, object? value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName(filterOperator), Value = value };

    // The items of those runs, in pieces, within the caller's tenants.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, IExecutionItem>>> ReadItemsById(
        IReadOnlyList<Guid> runIds, ExecutionTenantScope scope, int chunkSize, CancellationToken cancellationToken)
    {
        var items = new Dictionary<Guid, IExecutionItem>();
        foreach (var piece in runIds.Chunk(chunkSize))
        {
            var query = new QueryCommand<ExecutionItem>
            {
                Filter = Scoped(new FilterCondition
                {
                    PropertyName = "Id",
                    Operator = FilterOperators.ByName("In"),
                    Value = piece.Cast<object?>().ToList()
                }, scope)
            };
            var read = await Gateway.Execute<IEnumerable<ExecutionItem>>(
                query, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
                return read.PassUp<IReadOnlyDictionary<Guid, IExecutionItem>>();

            foreach (var row in readValue)
                items[row.Id] = new ExecutionItemRecord(row);
        }

        return Result<IReadOnlyDictionary<Guid, IExecutionItem>>.Succeeded(items);
    }

    private static FilterExpression? BuildListFilter(
        IExecutionItemType? itemType,
        IExecutionStateType? state,
        string? correlationId,
        Guid? rootId,
        ExecutionTenantScope scope)
    {
        var conditions = new List<FilterCondition>();

        if (scope.TenantTerm() is { } tenant)
            conditions.Add(tenant);

        if (itemType != null)
        {
            conditions.Add(new FilterCondition
            {
                PropertyName = "ItemType",
                Operator = FilterOperators.ByName("Equal"),
                Value = itemType.Name
            });
        }

        if (state != null)
        {
            conditions.Add(new FilterCondition
            {
                PropertyName = "State",
                Operator = FilterOperators.ByName("Equal"),
                Value = state.Name
            });
        }

        if (!string.IsNullOrEmpty(correlationId))
        {
            conditions.Add(new FilterCondition
            {
                PropertyName = "CorrelationId",
                Operator = FilterOperators.ByName("Equal"),
                Value = correlationId
            });
        }

        if (rootId is { } root)
        {
            conditions.Add(new FilterCondition
            {
                PropertyName = "RootExecutionItemId",
                Operator = FilterOperators.ByName("Equal"),
                Value = root
            });
        }

        if (conditions.Count == 0)
            return null;

        if (conditions.Count == 1)
            return new FilterExpression { Root = conditions[0] };

        return new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes = conditions.Cast<IFilterNode>().ToList()
            }
        };
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid RootId, Guid? ParentTenantId, bool RootsOwnTree)>> ValidateParent(
        IExecutionItemType itemType,
        string name,
        Guid? parentId,
        CancellationToken cancellationToken)
    {
        if (!parentId.HasValue)
        {
            return Result<(Guid, Guid?, bool)>.Succeeded((Guid.NewGuid(), null, true));
        }

        // Scoped like every other read: a parent the caller does not reach is a parent not found. The read may reach further than the caller
        // may change (a run of the global tenant reads every tenant's items), so ResolveTenant judges the tenant the child takes. A read that
        // failed is passed up as it failed (FDW-7989).
        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<(Guid, Guid?, bool)>();

        var domainResult = await GetItemInternal(parentId.Value, reachValue!, cancellationToken).ConfigureAwait(false);
        if (domainResult.IsCancelled)
        {
            return domainResult.PassUp<(Guid RootId, Guid? ParentTenantId, bool RootsOwnTree)>();
        }

        if (!domainResult.HasSucceeded(out var domain))
        {
            return FailureCategory.IsMissing(domainResult)
                ? Failure.From(OperationsLog<ExecutionTrackingService>.ParentExecutionItemNotFound(_logger, parentId.Value, name))
                : domainResult.PassUp<(Guid, Guid?, bool)>();
        }

        var parentItem = domain!;
        var parentType = ExecutionItemTypes.ByName(parentItem.ItemType);

        if (!parentType.CanContain(itemType))
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.InvalidContainment(_logger, parentType.Name, itemType.Name));
        }

        // Why a child of an item that hands its work on roots its own tree (FDW-9505): the run a fire starts goes on after the fire ends, and its stages are
        // listed by the run's Id as their root. The child still takes the parent's tenant.
        return Result<(Guid, Guid?, bool)>.Succeeded((parentItem.RootExecutionItemId, parentItem.TenantId, parentType.HandsWorkOn));
    }

    // The tenant a new item belongs to. A child is its parent's; a root states its own. Either way the tenant is one the caller may change, so a
    // caller that reads further than it changes (a run of the global tenant) records nothing in another tenant's run. Nothing is assumed when the
    // tenant is missing or empty, and nothing is recorded under a parent that was recorded with the empty tenant (FDW-7989).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> ResolveTenant(
        string name, Guid? tenantId, Guid? parentId, Guid? parentTenantId, CancellationToken cancellationToken)
    {
        var changes = await ChangeScope(cancellationToken).ConfigureAwait(false);
        if (!changes.HasSucceeded(out var changesValue))
            return changes.PassUp<Guid>();

        if (parentId is { } parent && parentTenantId is { } inherited)
            return ResolveChildTenant(name, tenantId, parent, inherited, changesValue!);

        if (tenantId is not { } rootTenant)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantRequired(_logger, name));

        return OneTheCallerChanges(name, rootTenant, changesValue!);
    }

    [ReturnsResultCodes(91003)]
    [ReturnsResultCodeRange(21005, 21007)]
    private Result<Guid> ResolveChildTenant(string name, Guid? tenantId, Guid parent, Guid inherited, ExecutionTenantScope changes)
    {
        if (inherited == Guid.Empty)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionParentHasNoTenant(_logger, name, parent));

        if (tenantId is { } stated && stated != inherited)
        {
            return stated == Guid.Empty
                ? Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantEmpty(_logger, name))
                : Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantDiffersFromParent(_logger, name, stated, parent, inherited));
        }

        return OneTheCallerChanges(name, inherited, changes);
    }

    [ReturnsResultCodeRange(21006, 21007)]
    private Result<Guid> OneTheCallerChanges(string name, Guid tenant, ExecutionTenantScope changes)
    {
        if (tenant == Guid.Empty)
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantEmpty(_logger, name));

        return changes.Reaches(tenant)
            ? Result<Guid>.Succeeded(tenant)
            : Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionTenantNotCallers(_logger, name, tenant));
    }

    // The tenants whose items the caller reads, and the narrower set whose items it changes (FDW-7989).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<ExecutionTenantScope>> ReadScope(CancellationToken cancellationToken)
        => _scopes.ToReadItems(_authContext.Current, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<ExecutionTenantScope>> ChangeScope(CancellationToken cancellationToken)
        => _scopes.ToChangeItems(_authContext.Current, cancellationToken);

    // One item, among those the caller may change.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionItem>> GetItemToChange(Guid executionItemId, CancellationToken cancellationToken)
    {
        var scope = await ChangeScope(cancellationToken).ConfigureAwait(false);
        return !scope.HasSucceeded(out var scopeValue)
            ? scope.PassUp<ExecutionItem>()
            : await GetItemInternal(executionItemId, scopeValue!, cancellationToken).ConfigureAwait(false);
    }

    private static FilterExpression Scoped(FilterCondition condition, ExecutionTenantScope scope)
    {
        if (scope.TenantTerm() is not { } tenant)
            return new FilterExpression { Root = condition };

        return new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes = [condition, tenant]
            }
        };
    }

    [ReturnsResultCodeRange(41000, 41001)]
    private Result ValidateStateTransition(
        Guid executionItemId,
        IExecutionStateType currentState,
        IExecutionStateType newState)
    {
        if (currentState.IsTerminal)
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionItemAlreadyCompleted(_logger, executionItemId, currentState.Name));
        }

        if (!currentState.CanTransitionTo(newState.Name))
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.InvalidStateTransition(_logger, executionItemId, currentState.Name, newState.Name));
        }

        return Result.Succeeded();
    }

    private static void ApplyTimingFields(ExecutionItem item, IExecutionStateType newState)
    {
        if (string.Equals(newState.Name, ExecutionStateTypes.Running.Name, StringComparison.Ordinal) && !item.StartedAt.HasValue)
        {
            item.StartedAt = DateTimeOffset.UtcNow;
        }

        if (newState.IsTerminal && !item.CompletedAt.HasValue)
        {
            item.CompletedAt = DateTimeOffset.UtcNow;
            if (item.StartedAt.HasValue)
            {
                item.DurationMs = (long)(item.CompletedAt.Value - item.StartedAt.Value).TotalMilliseconds;
            }
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionItem>> GetItemInternal(
        Guid executionItemId,
        ExecutionTenantScope scope,
        CancellationToken cancellationToken)
    {
        var queryCommand = new QueryCommand<ExecutionItem>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = "Id",
                    Operator = FilterOperators.ByName("Equal"),
                    Value = executionItemId
                }
            }
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionItem>>(
            queryCommand, TargetFor(ContainerNameExecutionItem), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
        {
            return result.PassUp<ExecutionItem>();
        }

        // An item of a tenant the caller does not reach answers exactly as one that does not exist, so no
        // read, transition, event or completion can touch another tenant's execution.
        var item = resultValue?.FirstOrDefault();
        if (item == null || !scope.Reaches(item.TenantId))
        {
            return Failure.From(OperationsLog<ExecutionTrackingService>.ExecutionItemNotFound(_logger, executionItemId));
        }

        return Result<ExecutionItem>.Succeeded(item);
    }

    // The number the next event of an item takes: one past its newest event's, or the first number when it has none. A failed read
    // fails the caller with its own code; a guessed number could repeat one the item holds (FDW-4945).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> GetNextSequenceNumber(Guid executionItemId, CancellationToken cancellationToken)
    {
        var queryCommand = new QueryCommand<ExecutionEvent>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = "ExecutionItemId",
                    Operator = FilterOperators.ByName("Equal"),
                    Value = executionItemId
                }
            },
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField
                    {
                        PropertyName = "SequenceNumber",
                        Direction = SortDirections.Descending
                    }
                ]
            },
            Paging = new PagingExpression { Skip = 0, Take = 1 }
        };

        var result = await Gateway.Execute<IEnumerable<ExecutionEvent>>(
            queryCommand, TargetFor(ContainerNameExecutionEvent), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result.Caused(OperationsLog<ExecutionTrackingService>.EventSequenceUnread(_logger, executionItemId)).WithoutValue().PassUp<int>();

        var lastEvent = resultValue?.FirstOrDefault();
        return Result<int>.Succeeded(lastEvent is null ? FirstSequenceNumber : lastEvent.SequenceNumber + 1);
    }

    private async Task EmitTerminalNotifications(
        ExecutionItem item,
        IExecutionStateType targetState,
        bool success,
        CancellationToken cancellationToken)
    {
        try
        {
            if (_notificationProvider is null || _notificationRuleProvider is null)
            {
                OperationsLog<ExecutionTrackingService>.NotificationsSkippedNotConfigured(_logger, item.Id);
                return;
            }

            // Only the root of a tree is reported, once for the whole tree. The root of a run a fire started has a parent, the fire, and is reported; the fire,
            // which hands its work on, is never (FDW-9505).
            if (item.RootExecutionItemId != item.Id || ExecutionItemTypes.ByName(item.ItemType).HandsWorkOn)
            {
                return;
            }

            var rulesResult = await NotificationRulesOf(item, _notificationRuleProvider, cancellationToken).ConfigureAwait(false);
            if (!rulesResult.HasSucceeded(out var rules))
            {
                // The run has ended and its end is written; the notifications of an ended run are no part of its result.
                rulesResult.LogAndEnd(reason => OperationsLog<ExecutionTrackingService>.NotificationRulesLoadFailed(_logger, item.Id, reason.Message));
                return;
            }

            var record = new ExecutionItemRecord(item);
            var pipelineId = SubjectOf(item, ExecutionSubjectKinds.Pipeline);
            var scheduleId = await ScheduleOf(item, rules!, cancellationToken).ConfigureAwait(false);

            foreach (var rule in rules!)
            {
                if (!rule.IsEnabled)
                {
                    continue;
                }

                if (!NotificationRuleScope.Covers(rule, record.RootId, pipelineId, scheduleId))
                {
                    continue;
                }

                var metadata = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["ExecutionItemId"] = item.Id,
                    ["RootId"] = item.RootExecutionItemId,
                    ["State"] = targetState.Name,
                    ["Success"] = success,
                    ["ResultCode"] = item.ResultCode,
                    ["ResultMessage"] = item.ResultMessage
                };

                // Every rule that covers the run is asked, also one that only a pipeline's Send step can use: it names no recipient, or its service
                // sends only payloads. The end of a run has neither to give it, so it is passed over and is no failed send.
                var delivered = await NotificationRuleDelivery.DeliverIfAddressed(
                    _notificationProvider,
                    _notificationRuleProvider,
                    rule,
                    new RuleNotification
                    {
                        RuleName = rule.Name,
                        Subject = $"[{rule.Severity}] {item.Name} {targetState.Name}",
                        Message = BuildNotificationMessage(rule, record, targetState),
                        Metadata = metadata,
                        CorrelationId = item.CorrelationId
                    },
                    _logger,
                    cancellationToken).ConfigureAwait(false);

                LogDelivery(item.Id, rule, delivered);
            }
        }
        catch (OperationCanceledException ex)
        {
            _ = ex;
        }
        catch (Exception ex)
        {
            OperationsLog<ExecutionTrackingService>.NotificationEmissionError(_logger, item.Id, ex);
        }
    }

    // The rules of the item's tenant and those the platform shares. The end of a run is written as the system, which reads the rules of every tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<INotificationRuleImplementationConfiguration>>> NotificationRulesOf(
        ExecutionItem item, INotificationRuleConfigurationProvider rules, CancellationToken cancellationToken)
    {
        // No rule has the empty tenant, so only the shared ones are read.
        if (item.TenantId == Guid.Empty)
        {
            OperationsLog<ExecutionTrackingService>.NotificationTenantAbsent(_logger, item.Id);
        }

        return rules.ReadEvery(
            default(IFilterExpression).Within(MemberScope.OrPlatform(MemberScope.OfTenant(item.TenantId))),
            null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken);
    }

    private void LogDelivery(Guid itemId, INotificationRuleImplementationConfiguration rule, Result<bool> delivered)
    {
        if (delivered.HasSucceeded(out var isSent))
        {
            if (!isSent)
            {
                OperationsLog<ExecutionTrackingService>.NotificationRuleNotAddressed(_logger, itemId, rule.Name, rule.NotificationServiceName);
                return;
            }

            OperationsLog<ExecutionTrackingService>.NotificationSent(_logger, itemId, rule.Name, rule.NotificationServiceName);
        }
        else if (delivered.Code == NotificationResultCodes.ByName("ChannelNotFound"))
        {
            OperationsLog<ExecutionTrackingService>.NotificationChannelUnresolved(_logger, rule.Name, rule.NotificationServiceName);
        }
        else if (delivered.Code == NotificationResultCodes.ByName("RuleSeverityInvalid"))
        {
            OperationsLog<ExecutionTrackingService>.NotificationSeverityInvalid(_logger, rule.Name, rule.Severity);
        }
        else
        {
            OperationsLog<ExecutionTrackingService>.NotificationSendFailed(_logger, itemId, rule.Name, rule.NotificationServiceName);
        }
    }

    // The item's subject, when the item's type has a subject of the kind.
    private static Guid? SubjectOf(ExecutionItem item, IExecutionSubjectKind kind)
        => string.Equals(ExecutionItemTypes.ByName(item.ItemType).SubjectKind.Name, kind.Name, StringComparison.Ordinal) ? item.SubjectId : null;

    // The schedule that started the run: the subject of the fire the run is a child of. The fire is read only when a rule is limited to a schedule.
    private async Task<Guid?> ScheduleOf(
        ExecutionItem item, IReadOnlyList<INotificationRuleImplementationConfiguration> rules, CancellationToken cancellationToken)
    {
        if (item.ParentExecutionItemId is not { } fireId || !rules.Any(rule => rule.IsEnabled && rule.ScheduleId.HasValue))
        {
            return null;
        }

        var fire = await GetItemInternal(fireId, ExecutionTenantScope.Only(item.TenantId), cancellationToken).ConfigureAwait(false);
        if (!fire.HasSucceeded(out var started) || started is null)
        {
            // The run has ended and its end is written; the notifications of an ended run are no part of its result.
            fire.LogAndEnd(_ => OperationsLog<ExecutionTrackingService>.NotificationScheduleUnread(_logger, item.Id, fireId));
            return null;
        }

        return SubjectOf(started, ExecutionSubjectKinds.Schedule);
    }

    private static string BuildNotificationMessage(
        INotificationRuleImplementationConfiguration rule,
        ExecutionItemRecord record,
        IExecutionStateType targetState)
    {
        if (!string.IsNullOrEmpty(rule.Template))
        {
            return rule.Template
                .Replace("{Name}", record.Name, StringComparison.Ordinal)
                .Replace("{State}", targetState.Name, StringComparison.Ordinal)
                .Replace("{ResultCode}", record.ResultCode ?? string.Empty, StringComparison.Ordinal)
                .Replace("{ResultMessage}", record.ResultMessage ?? string.Empty, StringComparison.Ordinal)
                .Replace("{RootId}", record.RootId.ToString(), StringComparison.Ordinal);
        }

        var baseMessage = $"Execution '{record.Name}' {targetState.Name}.";
        if (!string.IsNullOrEmpty(record.ResultCode))
        {
            baseMessage += $" Code: {record.ResultCode}.";
        }

        if (!string.IsNullOrEmpty(record.ResultMessage))
        {
            baseMessage += $" {record.ResultMessage}";
        }

        return baseMessage;
    }
}
