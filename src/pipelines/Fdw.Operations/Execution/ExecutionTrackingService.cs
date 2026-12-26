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
    private readonly ILogger _logger;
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
    /// How many times a batch of events is written before it is refused when other writers take its numbers first (FDW-9639): the Operations option's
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
    public async Task<IGenericResult<IExecutionItem>> CreateItem(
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
            return GenericResult<IExecutionItem>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        if (string.IsNullOrWhiteSpace(name))
        {
            return GenericResult<IExecutionItem>.Failure(
                OperationsLog.ExecutionItemNameRequired(_logger));
        }

        // The item type says whether it executes a configuration (FDW-9505): a type whose kind takes a subject states it, and one whose kind takes none
        // states none. Nothing is assumed for a subject that is missing, and the empty Id is no subject.
        if (itemType.SubjectKind.TakesSubject && (subjectId is not { } subject || subject == Guid.Empty))
            return GenericResult<IExecutionItem>.Failure(OperationsLog.ExecutionSubjectNotStated(_logger, name, itemType.Name, itemType.SubjectKind.Name));
        if (!itemType.SubjectKind.TakesSubject && subjectId is { } stated)
            return GenericResult<IExecutionItem>.Failure(OperationsLog.ExecutionSubjectNotTaken(_logger, name, itemType.Name, stated));

        var parentValidation = await ValidateParent(itemType, name, parentId, cancellationToken).ConfigureAwait(false);
        if (!parentValidation.IsSuccess)
        {
            return parentValidation.ToNewResult<IExecutionItem>();
        }

        var (rootId, parentTenantId, rootsOwnTree) = parentValidation.Value;

        var tenantResult = await ResolveTenant(name, tenantId, parentId, parentTenantId, cancellationToken).ConfigureAwait(false);
        if (!tenantResult.IsSuccess)
        {
            return tenantResult.ToNewResult<IExecutionItem>();
        }

        var poco = ExecutionItemRecord.CreatePoco(itemType, name, parentId, rootId, tenantResult.Value, subjectId, dueAt, correlationId, triggerSource, parameters);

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
        if (written.IsFailure)
            return written.ToNewResult<IExecutionItem>();

        OperationsLog.ExecutionItemCreated(_logger, poco.Id, name, itemType.Name);

        return GenericResult<IExecutionItem>.Success(new ExecutionItemRecord(poco));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> TransitionState(
        Guid executionItemId,
        IExecutionStateType newState,
        string? message = null,
        string? actor = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        // Why the read's own failure is passed up (FDW-7989): a store that could not be read is not an item that is not there.
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (!itemResult.IsSuccess)
        {
            return itemResult;
        }

        var item = itemResult.Value!;
        var currentState = ExecutionStateTypes.ByName(item.State);

        var validationResult = ValidateStateTransition(executionItemId, currentState, newState);
        if (!validationResult.IsSuccess)
        {
            return validationResult;
        }

        item.State = newState.Name;
        ApplyTimingFields(item, newState);

        var moved = await MoveRead(item, currentState, TransitionSets, message, actor, cancellationToken).ConfigureAwait(false);
        if (moved.IsFailure)
            return moved;

        OperationsLog.StateTransitionRecorded(_logger, executionItemId, currentState.Name, newState.Name);

        return GenericResult.Success();
    }

    // A change of an item read by its Id with its StateChange event, in one transaction (as a held item's move): the update changes the item only while it is
    // still in the state it was read in, and the event takes the number after the newest, read once, written again after the newest when another writer took
    // it. Why: read, number, update and insert were four separate calls, so a writer between them moved the item from under the change, and an insert
    // refused for a taken number left the state changed without its event.
    private async Task<IGenericResult> MoveRead(
        ExecutionItem item, IExecutionStateType read, IReadOnlyList<string> sets, string? message, string? actor, CancellationToken cancellationToken)
    {
        var written = await WriteWithEvents(
            item.Id,
            null,
            first => [ExecutionEventRecord.CreatePoco(item.Id, first, StateChangeEvent, read.Name, item.State, message, null, actor)],
            (unit, token) => ChangeState(unit, item, read, sets, token),
            cancellationToken).ConfigureAwait(false);
        return written.IsFailure ? written : GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IExecutionEvent>> RecordEvent(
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
            return GenericResult<IExecutionEvent>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        // The item must be one the caller may change; a read that failed is passed up as it failed (FDW-7989).
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (!itemResult.IsSuccess)
        {
            return itemResult.ToNewResult<IExecutionEvent>();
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
        if (written.IsFailure)
            return written.ToNewResult<IExecutionEvent>();

        OperationsLog.EventRecorded(_logger, executionItemId, eventType);

        return GenericResult<IExecutionEvent>.Success(new ExecutionEventRecord(eventPoco!));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Complete(
        Guid executionItemId,
        bool success,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        return await CloseItem(
            executionItemId, success ? ExecutionStateTypes.Completed : ExecutionStateTypes.Failed, success, resultCode, resultMessage, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Close(
        Guid executionItemId,
        IExecutionStateType finalState,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return GenericResult.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        // Why the state says whether the end was a success (FDW-9505): a fire closed Completed is a success, and the notification rules hear it as one.
        return finalState.IsTerminal
            ? await CloseItem(executionItemId, finalState, finalState.IsSuccess, resultCode, resultMessage, cancellationToken).ConfigureAwait(false)
            : GenericResult.Failure(OperationsLog.StateIsNotTerminal(_logger, executionItemId, finalState.Name));
    }

    // Ends the item in the given terminal state: stores its result, moves its state and tells the notification rules, for the root item only.
    private async Task<IGenericResult> CloseItem(
        Guid executionItemId,
        IExecutionStateType targetState,
        bool success,
        string? resultCode,
        string? resultMessage,
        CancellationToken cancellationToken)
    {
        var itemResult = await GetItemToChange(executionItemId, cancellationToken).ConfigureAwait(false);
        if (!itemResult.IsSuccess)
        {
            return itemResult;
        }

        var item = itemResult.Value!;

        // Why nothing is written to an item that has already ended (FDW-6986): its result is the first end's. Writing the code and the message before the transition is refused would leave a state
        // that says one thing and a reason that says another, and a run's second end (a run cut off after the recovery of half-done runs closed it) must not do that.
        var ended = ExecutionStateTypes.ByName(item.State);
        if (ended.IsTerminal)
        {
            return GenericResult.Failure(OperationsLog.ExecutionItemAlreadyCompleted(_logger, executionItemId, ended.Name));
        }

        var validationResult = ValidateStateTransition(executionItemId, ended, targetState);
        if (validationResult.IsFailure)
            return validationResult;

        // Why one update of the result and the state, from the one read: the close read the item again to move its state, and wrote the result apart from it.
        item.ResultCode = resultCode;
        item.ResultMessage = resultMessage;
        item.State = targetState.Name;
        ApplyTimingFields(item, targetState);

        var moved = await MoveRead(item, ended, CloseSets, resultMessage, null, cancellationToken).ConfigureAwait(false);
        if (moved.IsFailure)
            return moved;

        OperationsLog.StateTransitionRecorded(_logger, executionItemId, ended.Name, targetState.Name);

        if (success)
        {
            OperationsLog.ExecutionItemCompletedSuccess(_logger, executionItemId);
        }
        else
        {
            OperationsLog.ExecutionItemCompletedFailure(_logger, executionItemId, resultCode);
        }

        await EmitTerminalNotifications(item, targetState, success, cancellationToken).ConfigureAwait(false);

        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IExecutionItem>> GetItem(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult<IExecutionItem>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        // Why the failure is passed up as it is (FDW-8038): a read that failed says so, and only a read that found no item the caller reaches says not found.
        var scope = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (scope.IsFailure)
            return scope.ToNewResult<IExecutionItem>();

        var result = await GetItemInternal(executionItemId, scope.Value!, cancellationToken).ConfigureAwait(false);
        return !result.IsSuccess || result.Value is not { } item
            ? result.ToNewResult<IExecutionItem>()
            : GenericResult<IExecutionItem>.Success(new ExecutionItemRecord(item));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IExecutionEvent>>> GetEvents(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult<IReadOnlyList<IExecutionEvent>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        // Why the item is read first: events carry no tenant of their own; they are the item's, so an
        // item the caller does not reach has no events for them -- the same answer as an unknown id.
        // A read that failed is not such an item, so its failure is passed up (FDW-7989).
        // The reach that could not be worked out is not a missing item either.
        var scope = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (scope.IsFailure)
            return scope.ToNewResult<IReadOnlyList<IExecutionEvent>>();

        var itemResult = await GetItemInternal(executionItemId, scope.Value!, cancellationToken).ConfigureAwait(false);
        if (!itemResult.IsSuccess)
        {
            return FailureCategory.IsMissing(itemResult)
                ? GenericResult<IReadOnlyList<IExecutionEvent>>.Success(new List<IExecutionEvent>())
                : itemResult.ToNewResult<IReadOnlyList<IExecutionEvent>>();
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
        if (!result.IsSuccess)
        {
            return result.ToNewResult<IReadOnlyList<IExecutionEvent>>();
        }

        var events = result.Value?.Select(e => (IExecutionEvent)new ExecutionEventRecord(e)).ToList()
            ?? [];

        return GenericResult<IReadOnlyList<IExecutionEvent>>.Success(events);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IExecutionItem>>> GetChildren(
        Guid parentId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult<IReadOnlyList<IExecutionItem>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<IReadOnlyList<IExecutionItem>>();

        var scope = reach.Value!;
        if (scope.ReachesNothing)
            return GenericResult<IReadOnlyList<IExecutionItem>>.Success(new List<IExecutionItem>());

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
        if (!result.IsSuccess)
        {
            return result.ToNewResult<IReadOnlyList<IExecutionItem>>();
        }

        var items = result.Value?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        return GenericResult<IReadOnlyList<IExecutionItem>>.Success(items);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IExecutionItem>>> GetItems(
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        // Reported here rather than refused at registration: a host that never tracks an
        // execution is not misconfigured for having no operational store.
        if (!StoreIsNamed)
            return GenericResult<IReadOnlyList<IExecutionItem>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<IReadOnlyList<IExecutionItem>>();

        var scope = reach.Value!;
        if (scope.ReachesNothing)
            return GenericResult<IReadOnlyList<IExecutionItem>>.Success(new List<IExecutionItem>());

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
        if (!result.IsSuccess)
        {
            return result.ToNewResult<IReadOnlyList<IExecutionItem>>();
        }

        var items = result.Value?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        if (items.Count == 0)
        {
            OperationsLog.CorrelationIdNotFound(_logger, correlationId);
        }
        else
        {
            OperationsLog.CorrelationIdFound(_logger, correlationId, items.Count);
        }

        return GenericResult<IReadOnlyList<IExecutionItem>>.Success(items);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IPagedResponse<IExecutionItem>>> ListExecutions(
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
            return GenericResult<IPagedResponse<IExecutionItem>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<IPagedResponse<IExecutionItem>>();

        var scope = reach.Value!;
        if (scope.ReachesNothing)
        {
            return GenericResult<IPagedResponse<IExecutionItem>>.Success(
                new PagedResponse<IExecutionItem>(new List<IExecutionItem>(), page, pageSize, 0));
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
        if (!result.IsSuccess)
            return result.ToNewResult<IPagedResponse<IExecutionItem>>();

        var items = result.Value?.Select(i => (IExecutionItem)new ExecutionItemRecord(i)).ToList()
            ?? [];

        var totalEstimate = items.Count < pageSize
            ? (long)((page - 1) * pageSize + items.Count)
            : (long)((page + 1) * pageSize);

        var paged = new PagedResponse<IExecutionItem>(items, page, pageSize, totalEstimate);
        return GenericResult<IPagedResponse<IExecutionItem>>.Success(paged);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyDictionary<string, IExecutionItem>>> GetLatestRuns(
        IReadOnlyCollection<string> pipelineNames,
        CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
            return GenericResult<IReadOnlyDictionary<string, IExecutionItem>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));
        if (_latestRunsChunkSize is not { } chunkSize)
            return GenericResult<IReadOnlyDictionary<string, IExecutionItem>>.Failure(OperationsLog.LatestRunsChunkSizeNotStated(_logger));
        if (pipelineNames.Any(string.IsNullOrWhiteSpace))
            return GenericResult<IReadOnlyDictionary<string, IExecutionItem>>.Failure(OperationsLog.LatestRunsNameBlank(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<IReadOnlyDictionary<string, IExecutionItem>>();

        var scope = reach.Value!;
        var names = pipelineNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (scope.ReachesNothing || names.Count == 0)
            return GenericResult<IReadOnlyDictionary<string, IExecutionItem>>.Success(new Dictionary<string, IExecutionItem>(StringComparer.OrdinalIgnoreCase));

        var ids = await new LatestPipelineRunReader(Gateway, _dataStoreName!, chunkSize, _logger)
            .LatestIds(names, scope, cancellationToken).ConfigureAwait(false);
        if (ids.IsFailure)
            return ids.ToNewResult<IReadOnlyDictionary<string, IExecutionItem>>();

        var items = await ReadItemsById(ids.Value!.Values.ToList(), scope, chunkSize, cancellationToken).ConfigureAwait(false);
        if (items.IsFailure)
            return items.ToNewResult<IReadOnlyDictionary<string, IExecutionItem>>();

        // A run row whose item the caller cannot read (purged, or another tenant's) leaves its pipeline without a run: "none", not a failure.
        var latest = new Dictionary<string, IExecutionItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (ids.Value.TryGetValue(name, out var id) && items.Value!.TryGetValue(id, out var item))
                latest[name] = item;
        }

        OperationsLog.LatestRunsRead(_logger, latest.Count, names.Count, (names.Count + chunkSize - 1) / chunkSize, chunkSize);
        return GenericResult<IReadOnlyDictionary<string, IExecutionItem>>.Success(latest);
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IExecutionItem>>> Running(
        IExecutionItemType itemType,
        Guid? subjectId,
        CancellationToken cancellationToken = default)
        => ReadSubject(nameof(Running), itemType, subjectId, [Condition(nameof(ExecutionItem.CompletedAt), "IsNull", null)],
            nameof(ExecutionItem.CreatedAt), null, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IExecutionItem>>> NewestEnded(
        IExecutionItemType itemType,
        Guid subjectId,
        int count,
        CancellationToken cancellationToken = default)
    {
        if (count < 1)
            return Task.FromResult<IGenericResult<IReadOnlyList<IExecutionItem>>>(
                GenericResult<IReadOnlyList<IExecutionItem>>.Failure(OperationsLog.ExecutionReadCountInvalid(_logger, itemType.Name, count)));

        return ReadSubject(nameof(NewestEnded), itemType, subjectId, [Condition(nameof(ExecutionItem.CompletedAt), "IsNotNull", null)],
            nameof(ExecutionItem.CompletedAt), count, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<ExecutionItemFound>> Last(
        IExecutionItemType itemType,
        Guid subjectId,
        CancellationToken cancellationToken = default)
    {
        var read = await ReadSubject(nameof(Last), itemType, subjectId, [], nameof(ExecutionItem.CreatedAt), 1, cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.ToNewResult<ExecutionItemFound>()
            : GenericResult<ExecutionItemFound>.Success(new ExecutionItemFound(read.Value!));
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IExecutionItem>>> EndedBetween(
        IExecutionItemType itemType,
        Guid? subjectId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        if (from >= to)
            return Task.FromResult<IGenericResult<IReadOnlyList<IExecutionItem>>>(
                GenericResult<IReadOnlyList<IExecutionItem>>.Failure(OperationsLog.ExecutionWindowInvalid(_logger, itemType.Name, from, to)));

        return ReadSubject(nameof(EndedBetween), itemType, subjectId,
            [Condition(nameof(ExecutionItem.CompletedAt), "GreaterThanOrEqual", from), Condition(nameof(ExecutionItem.CompletedAt), "LessThan", to)],
            nameof(ExecutionItem.CompletedAt), null, cancellationToken);
    }

    // One read of the items of a type (and a subject, when stated) within the caller's tenants, newest first by the field given (FDW-9505). Served by
    // IX_ops_ExecutionItem_Subject; the four subject reads differ only in their terms, their ordering and how many they take.
    private async Task<IGenericResult<IReadOnlyList<IExecutionItem>>> ReadSubject(
        string read,
        IExecutionItemType itemType,
        Guid? subjectId,
        IReadOnlyList<FilterCondition> terms,
        string newestBy,
        int? take,
        CancellationToken cancellationToken)
    {
        if (!StoreIsNamed)
            return GenericResult<IReadOnlyList<IExecutionItem>>.Failure(OperationsLog.OperationalConnectionNotSet(_logger));

        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<IReadOnlyList<IExecutionItem>>();

        var scope = reach.Value!;
        if (scope.ReachesNothing)
        {
            OperationsLog.ExecutionItemsRead(_logger, read, itemType.Name, subjectId, 0);
            return GenericResult<IReadOnlyList<IExecutionItem>>.Success([]);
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
        if (result.IsFailure)
            return result.ToNewResult<IReadOnlyList<IExecutionItem>>();

        IReadOnlyList<IExecutionItem> items = [.. (result.Value ?? []).Select(row => (IExecutionItem)new ExecutionItemRecord(row))];
        OperationsLog.ExecutionItemsRead(_logger, read, itemType.Name, subjectId, items.Count);
        return GenericResult<IReadOnlyList<IExecutionItem>>.Success(items);
    }

    private static FilterCondition Condition(string property, string filterOperator, object? value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName(filterOperator), Value = value };

    // The items of those runs, in pieces, within the caller's tenants.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, IExecutionItem>>> ReadItemsById(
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
            if (read.IsFailure)
                return read.ToNewResult<IReadOnlyDictionary<Guid, IExecutionItem>>();

            foreach (var row in read.Value ?? [])
                items[row.Id] = new ExecutionItemRecord(row);
        }

        return GenericResult<IReadOnlyDictionary<Guid, IExecutionItem>>.Success(items);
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

    private async Task<IGenericResult<(Guid RootId, Guid? ParentTenantId, bool RootsOwnTree)>> ValidateParent(
        IExecutionItemType itemType,
        string name,
        Guid? parentId,
        CancellationToken cancellationToken)
    {
        if (!parentId.HasValue)
        {
            return GenericResult<(Guid, Guid?, bool)>.Success((Guid.NewGuid(), null, true));
        }

        // Scoped like every other read: a parent the caller does not reach is a parent not found. The read may reach further than the caller
        // may change (a run of the global tenant reads every tenant's items), so ResolveTenant judges the tenant the child takes. A read that
        // failed is passed up as it failed (FDW-7989).
        var reach = await ReadScope(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach.ToNewResult<(Guid, Guid?, bool)>();

        var domainResult = await GetItemInternal(parentId.Value, reach.Value!, cancellationToken).ConfigureAwait(false);
        if (!domainResult.IsSuccess)
        {
            return FailureCategory.IsMissing(domainResult)
                ? GenericResult<(Guid, Guid?, bool)>.Failure(OperationsLog.ParentExecutionItemNotFound(_logger, parentId.Value, name))
                : domainResult.ToNewResult<(Guid, Guid?, bool)>();
        }

        var parentItem = domainResult.Value!;
        var parentType = ExecutionItemTypes.ByName(parentItem.ItemType);

        if (!parentType.CanContain(itemType))
        {
            return GenericResult<(Guid, Guid?, bool)>.Failure(
                OperationsLog.InvalidContainment(_logger, parentType.Name, itemType.Name));
        }

        // Why a child of an item that hands its work on roots its own tree (FDW-9505): the run a fire starts goes on after the fire ends, and its stages are
        // listed by the run's Id as their root. The child still takes the parent's tenant.
        return GenericResult<(Guid, Guid?, bool)>.Success((parentItem.RootExecutionItemId, parentItem.TenantId, parentType.HandsWorkOn));
    }

    // The tenant a new item belongs to. A child is its parent's; a root states its own. Either way the tenant is one the caller may change, so a
    // caller that reads further than it changes (a run of the global tenant) records nothing in another tenant's run. Nothing is assumed when the
    // tenant is missing or empty, and nothing is recorded under a parent that was recorded with the empty tenant (FDW-7989).
    private async Task<IGenericResult<Guid>> ResolveTenant(
        string name, Guid? tenantId, Guid? parentId, Guid? parentTenantId, CancellationToken cancellationToken)
    {
        var changes = await ChangeScope(cancellationToken).ConfigureAwait(false);
        if (changes.IsFailure)
            return changes.ToNewResult<Guid>();

        if (parentId is { } parent && parentTenantId is { } inherited)
            return ResolveChildTenant(name, tenantId, parent, inherited, changes.Value!);

        if (tenantId is not { } rootTenant)
            return GenericResult<Guid>.Failure(OperationsLog.ExecutionTenantRequired(_logger, name));

        return OneTheCallerChanges(name, rootTenant, changes.Value!);
    }

    private IGenericResult<Guid> ResolveChildTenant(string name, Guid? tenantId, Guid parent, Guid inherited, ExecutionTenantScope changes)
    {
        if (inherited == Guid.Empty)
            return GenericResult<Guid>.Failure(OperationsLog.ExecutionParentHasNoTenant(_logger, name, parent));

        if (tenantId is { } stated && stated != inherited)
        {
            return stated == Guid.Empty
                ? GenericResult<Guid>.Failure(OperationsLog.ExecutionTenantEmpty(_logger, name))
                : GenericResult<Guid>.Failure(OperationsLog.ExecutionTenantDiffersFromParent(_logger, name, stated, parent, inherited));
        }

        return OneTheCallerChanges(name, inherited, changes);
    }

    private IGenericResult<Guid> OneTheCallerChanges(string name, Guid tenant, ExecutionTenantScope changes)
    {
        if (tenant == Guid.Empty)
            return GenericResult<Guid>.Failure(OperationsLog.ExecutionTenantEmpty(_logger, name));

        return changes.Reaches(tenant)
            ? GenericResult<Guid>.Success(tenant)
            : GenericResult<Guid>.Failure(OperationsLog.ExecutionTenantNotCallers(_logger, name, tenant));
    }

    // The tenants whose items the caller reads, and the narrower set whose items it changes (FDW-7989).
    private Task<IGenericResult<ExecutionTenantScope>> ReadScope(CancellationToken cancellationToken)
        => _scopes.ToReadItems(_authContext.Current, cancellationToken);

    private Task<IGenericResult<ExecutionTenantScope>> ChangeScope(CancellationToken cancellationToken)
        => _scopes.ToChangeItems(_authContext.Current, cancellationToken);

    // One item, among those the caller may change.
    private async Task<IGenericResult<ExecutionItem>> GetItemToChange(Guid executionItemId, CancellationToken cancellationToken)
    {
        var scope = await ChangeScope(cancellationToken).ConfigureAwait(false);
        return scope.IsFailure
            ? scope.ToNewResult<ExecutionItem>()
            : await GetItemInternal(executionItemId, scope.Value!, cancellationToken).ConfigureAwait(false);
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

    private IGenericResult ValidateStateTransition(
        Guid executionItemId,
        IExecutionStateType currentState,
        IExecutionStateType newState)
    {
        if (currentState.IsTerminal)
        {
            return GenericResult.Failure(
                OperationsLog.ExecutionItemAlreadyCompleted(_logger, executionItemId, currentState.Name));
        }

        if (!currentState.CanTransitionTo(newState.Name))
        {
            return GenericResult.Failure(
                OperationsLog.InvalidStateTransition(_logger, executionItemId, currentState.Name, newState.Name));
        }

        return GenericResult.Success();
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

    private async Task<IGenericResult<ExecutionItem>> GetItemInternal(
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
        if (!result.IsSuccess)
        {
            return result.ToNewResult<ExecutionItem>();
        }

        // An item of a tenant the caller does not reach answers exactly as one that does not exist, so no
        // read, transition, event or completion can touch another tenant's execution.
        var item = result.Value?.FirstOrDefault();
        if (item == null || !scope.Reaches(item.TenantId))
        {
            return GenericResult<ExecutionItem>.Failure(
                OperationsLog.ExecutionItemNotFound(_logger, executionItemId));
        }

        return GenericResult<ExecutionItem>.Success(item);
    }

    // The number the next event of an item takes: one past its newest event's, or the first number when it has none. A failed read
    // fails the caller with its own code; a guessed number could repeat one the item holds (FDW-4945).
    private async Task<IGenericResult<int>> GetNextSequenceNumber(Guid executionItemId, CancellationToken cancellationToken)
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
        if (!result.IsSuccess)
            return GenericResult.Caused(result, OperationsLog.EventSequenceUnread(_logger, executionItemId)).ToNewResult<int>();

        var lastEvent = result.Value?.FirstOrDefault();
        return GenericResult<int>.Success(lastEvent is null ? FirstSequenceNumber : lastEvent.SequenceNumber + 1);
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
                OperationsLog.NotificationsSkippedNotConfigured(_logger, item.Id);
                return;
            }

            // Only the root of a tree is reported, once for the whole tree. The root of a run a fire started has a parent, the fire, and is reported; the fire,
            // which hands its work on, is never (FDW-9505).
            if (item.RootExecutionItemId != item.Id || ExecutionItemTypes.ByName(item.ItemType).HandsWorkOn)
            {
                return;
            }

            var rulesResult = await NotificationRulesOf(item, _notificationRuleProvider, cancellationToken).ConfigureAwait(false);
            if (!rulesResult.IsSuccess)
            {
                OperationsLog.NotificationRulesLoadFailed(_logger, item.Id);
                return;
            }

            var record = new ExecutionItemRecord(item);
            var pipelineId = SubjectOf(item, ExecutionSubjectKinds.Pipeline);
            var scheduleId = await ScheduleOf(item, rulesResult.Value!, cancellationToken).ConfigureAwait(false);

            foreach (var rule in rulesResult.Value!)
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

                var delivered = await NotificationRuleDelivery.Deliver(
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
            OperationsLog.NotificationEmissionError(_logger, item.Id, ex);
        }
    }

    // The rules of the item's tenant and those the platform shares. The end of a run is written as the system, which reads the rules of every tenant.
    private Task<IGenericResult<IReadOnlyList<INotificationRuleImplementationConfiguration>>> NotificationRulesOf(
        ExecutionItem item, INotificationRuleConfigurationProvider rules, CancellationToken cancellationToken)
    {
        // No rule has the empty tenant, so only the shared ones are read.
        if (item.TenantId == Guid.Empty)
        {
            OperationsLog.NotificationTenantAbsent(_logger, item.Id);
        }

        return rules.ReadEvery(
            default(IFilterExpression).Within(MemberScope.OrPlatform(MemberScope.OfTenant(item.TenantId))),
            null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken);
    }

    private void LogDelivery(Guid itemId, INotificationRuleImplementationConfiguration rule, IGenericResult delivered)
    {
        if (delivered.IsSuccess)
        {
            OperationsLog.NotificationSent(_logger, itemId, rule.Name, rule.NotificationServiceName);
        }
        else if (delivered.Code == NotificationResultCodes.ByName("ChannelNotFound"))
        {
            OperationsLog.NotificationChannelUnresolved(_logger, rule.Name, rule.NotificationServiceName);
        }
        else if (delivered.Code == NotificationResultCodes.ByName("RuleSeverityInvalid"))
        {
            OperationsLog.NotificationSeverityInvalid(_logger, rule.Name, rule.Severity);
        }
        else
        {
            OperationsLog.NotificationSendFailed(_logger, itemId, rule.Name, rule.NotificationServiceName);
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
        if (fire.IsFailure || fire.Value is null)
        {
            OperationsLog.NotificationScheduleUnread(_logger, item.Id, fireId);
            return null;
        }

        return SubjectOf(fire.Value, ExecutionSubjectKinds.Schedule);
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
