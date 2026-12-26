using Fdw.Services.Workspaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The store behind the promotion scenarios (FDW-8982): a unit of work that holds each write apart until the unit commits and drops them when it is
/// rolled back, and that keeps the <c>Owns</c> rows the workspaces hold, so what a scenario asserts is what the store holds after the unit, not the answer alone.
/// </summary>
/// <remarks>
/// It answers what the real service asks of a unit: the domain row of the workspace the unit updates, the rows of <c>WorkspaceResource</c> that match the
/// owning-row query of the claim (read through the filter the query states), the retire of one of those rows (answering the rows it retired, so the claim can
/// demand exactly one), and the write a mover makes when it moves an item, which hands the item's <c>Owns</c> row to the workspace the mover was told.
/// </remarks>
internal sealed class PromotionUnitStore(Guid targetWorkspaceId, string targetWorkspaceName, Guid targetTenantId) : IDataGatewayTransaction
{
    /// <summary>The container of the <c>Owns</c> rows.</summary>
    public const string OwnsContainer = "WorkspaceResource";

    /// <summary>The container of the workspace's own row, which the unit's save of the target writes.</summary>
    public const string WorkspaceContainer = "WorkspaceConfiguration";

    /// <summary>The container a mover writes to move an item.</summary>
    public const string MovedContainer = "PromotedItem";

    private readonly List<Dictionary<string, object?>> _rows = [];
    private readonly List<Action> _pending = [];
    private readonly List<string> _pendingContainers = [];
    private readonly HashSet<Guid> _retiredInUnit = [];
    private readonly Dictionary<Guid, (Guid Workspace, string ResourceType)> _destinations = [];

    /// <summary>Gets the containers of the writes the store took into the unit.</summary>
    public List<string> Made { get; } = [];

    /// <summary>Gets the containers of the writes the store holds after the unit ended.</summary>
    public List<string> Kept { get; } = [];

    /// <summary>Gets the ids of the items a mover wrote, in the order the movers wrote them (FDW-8983).</summary>
    public List<Guid> Arrived { get; } = [];

    /// <summary>Gets a value indicating whether the unit committed.</summary>
    public bool Committed { get; private set; }

    /// <summary>Gets a value indicating whether the unit was rolled back.</summary>
    public bool RolledBack { get; private set; }

    /// <inheritdoc />
    public bool IsActive => !Committed && !RolledBack;

    /// <summary>Holds an <c>Owns</c> row of a workspace for an item, as the store held it before the unit.</summary>
    /// <param name="workspaceId">The workspace the row hangs from.</param>
    /// <param name="resourceType">The kind of the item.</param>
    /// <param name="resourceId">The item.</param>
    public void Hold(Guid workspaceId, string resourceType, Guid resourceId) =>
        _rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Id"] = Guid.CreateVersion7(),
            ["WorkspaceConfigurationId"] = workspaceId,
            ["ResourceType"] = resourceType,
            ["ResourceId"] = resourceId,
            ["Relationship"] = "Owns",
            ["IsCurrent"] = true,
            ["IsDeleted"] = false,
        });

    /// <summary>Takes away every <c>Owns</c> row held for an item, outside any unit: what another caller's promotion did after this caller read the workspace.</summary>
    /// <param name="resourceType">The kind of the item.</param>
    /// <param name="resourceId">The item.</param>
    public void Lose(string resourceType, Guid resourceId) =>
        _rows.RemoveAll(row => Matches(row, resourceType, resourceId));

    /// <summary>Tells the store which workspace a mover's write of an item hands its <c>Owns</c> row to.</summary>
    /// <param name="resourceId">The item.</param>
    /// <param name="workspaceId">The workspace it moves to.</param>
    /// <param name="resourceType">The kind of the item.</param>
    public void Destination(Guid resourceId, Guid workspaceId, string resourceType) => _destinations[resourceId] = (workspaceId, resourceType);

    /// <summary>Finds whether the store holds a current <c>Owns</c> row of a workspace for an item.</summary>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="resourceType">The kind of the item.</param>
    /// <param name="resourceId">The item.</param>
    /// <returns>True when the row is held.</returns>
    public bool Owns(Guid workspaceId, string resourceType, Guid resourceId) =>
        _rows.Any(row => Matches(row, resourceType, resourceId) && row["WorkspaceConfigurationId"] is Guid held && held == workspaceId);

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        if (typeof(T) == typeof(IEnumerable<WorkspaceDomainConfiguration>))
            return Answer<T>(new[] { new WorkspaceDomainConfiguration { Id = targetWorkspaceId, TenantId = targetTenantId, Name = targetWorkspaceName, Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName } });

        if (typeof(T) == typeof(IEnumerable<Dictionary<string, object?>>))
            return Answer<T>(string.Equals(target.Container, OwnsContainer, StringComparison.Ordinal) ? Held(command) : WorkspaceRow());

        Made.Add(target.Container);
        _pendingContainers.Add(target.Container);
        if (string.Equals(target.Container, OwnsContainer, StringComparison.Ordinal))
            return Answer<T>(Retire(command));

        if (string.Equals(target.Container, MovedContainer, StringComparison.Ordinal))
            Arrive(command);

        return Answer<T>(new ConfigurationWriteResult([], null));
    }

    /// <inheritdoc />
    public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A promotion makes no write without a result.");

    /// <inheritdoc />
    public Task<IGenericResult> Commit(CancellationToken cancellationToken = default)
    {
        Committed = true;
        foreach (var write in _pending)
            write();

        Kept.AddRange(_pendingContainers);
        _pending.Clear();
        _pendingContainers.Clear();
        return Task.FromResult(GenericResult.Success());
    }

    /// <inheritdoc />
    public Task<IGenericResult> Rollback(CancellationToken cancellationToken = default)
    {
        RolledBack = true;
        _pending.Clear();
        _pendingContainers.Clear();
        _retiredInUnit.Clear();
        return Task.FromResult(GenericResult.Success());
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static Task<IGenericResult<T>> Answer<T>(object answer) =>
        Task.FromResult<IGenericResult<T>>(GenericResult<T>.Success((T)answer));

    private static bool Matches(Dictionary<string, object?> row, string resourceType, Guid resourceId) =>
        row["ResourceId"] is Guid held && held == resourceId && string.Equals((string?)row["ResourceType"], resourceType, StringComparison.Ordinal);

    // The row the unit's save of the workspace reads to find the workspace's own record.
    private Dictionary<string, object?>[] WorkspaceRow() =>
        [new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 7, ["Id"] = targetWorkspaceId }];

    // The rows the claim's query asks for: every held row whose columns equal each condition the query states.
    private Dictionary<string, object?>[] Held(IDataCommand command)
    {
        var conditions = Conditions((command.GetType().GetProperty("Filter")?.GetValue(command) as IFilterExpression)?.Root).ToList();
        return [.. _rows.Where(row => conditions.All(condition => row.TryGetValue(condition.PropertyName, out var held) && Equals(held, condition.Value)))];
    }

    private static IEnumerable<FilterCondition> Conditions(IFilterNode? node) => node switch
    {
        FilterCondition condition => [condition],
        FilterGroup group => group.Nodes.SelectMany(Conditions),
        _ => [],
    };

    // The retire of the rows named by their own Id: the unit answers the rows it retired and drops them when it commits.
    private ConfigurationWriteResult Retire(IDataCommand command)
    {
        if (command is not ConfigurationRetireCommand retire)
            throw new NotSupportedException($"A promotion retires an owning row with a retire command, not {command.GetType().Name}.");

        var ids = retire.KeyValues.OfType<Guid>().ToList();
        List<IReadOnlyDictionary<string, object?>> retired = [];
        foreach (var row in _rows.Where(row => row["Id"] is Guid linkId && ids.Contains(linkId)).ToList())
        {
            if (!_retiredInUnit.Add((Guid)row["Id"]!))
                continue;

            retired.Add(row);
            _pending.Add(() => _rows.Remove(row));
        }

        return new ConfigurationWriteResult(retired, null);
    }

    // A mover's write of an item: when the unit commits, the workspace the mover was told holds the item's Owns row.
    private void Arrive(IDataCommand command)
    {
        if (command is not ConfigurationRetireCommand moved)
            throw new NotSupportedException($"A mover writes an item with a retire command, not {command.GetType().Name}.");

        foreach (var itemId in moved.KeyValues.OfType<Guid>())
        {
            var (workspace, resourceType) = _destinations[itemId];
            Arrived.Add(itemId);
            _pending.Add(() => Hold(workspace, resourceType, itemId));
        }
    }
}
