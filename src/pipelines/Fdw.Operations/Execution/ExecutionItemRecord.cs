using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Operations.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;

namespace Fdw.Operations.Execution;

/// <summary>
/// Implementation of <see cref="IExecutionItem"/> backed by <see cref="ExecutionItem"/> POCO.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class ExecutionItemRecord : IExecutionItem
{
    private readonly ExecutionItem _data;
    private IReadOnlyDictionary<string, object?>? _parameters;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExecutionItemRecord"/> class.
    /// </summary>
    /// <param name="data">The underlying data.</param>
    public ExecutionItemRecord(ExecutionItem data)
    {
        _data = data;
    }

    /// <inheritdoc />
    public Guid Id => _data.Id;

    /// <inheritdoc />
    public Guid? ParentId => _data.ParentExecutionItemId;

    /// <inheritdoc />
    public Guid RootId => _data.RootExecutionItemId;

    /// <inheritdoc />
    public IExecutionItemType ItemType => ExecutionItemTypes.ByName(_data.ItemType);

    /// <inheritdoc />
    public IExecutionStateType State => ExecutionStateTypes.ByName(_data.State);

    /// <inheritdoc />
    public string Name => _data.Name;

    /// <inheritdoc />
    public string? CorrelationId => _data.CorrelationId;

    /// <inheritdoc />
    public string? TriggerSource => _data.TriggerSource;

    /// <inheritdoc />
    public DateTimeOffset CreatedAt => _data.CreatedAt;

    /// <inheritdoc />
    public DateTimeOffset? StartedAt => _data.StartedAt;

    /// <inheritdoc />
    public DateTimeOffset? CompletedAt => _data.CompletedAt;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, object?> Parameters
    {
        get
        {
            if (_parameters != null)
            {
                return _parameters;
            }

            if (string.IsNullOrEmpty(_data.Parameters))
            {
                _parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
                return _parameters;
            }

            try
            {
                var deserialized = JsonSerializer.Deserialize<Dictionary<string, object?>>(_data.Parameters);
                _parameters = deserialized != null
                    ? new Dictionary<string, object?>(deserialized, StringComparer.Ordinal)
                    : new Dictionary<string, object?>(StringComparer.Ordinal);
            }
            catch (JsonException ex)
            {
                _ = ex;
                _parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
            }

            return _parameters;
        }
    }

    /// <inheritdoc />
    public string? ResultCode => _data.ResultCode;

    /// <inheritdoc />
    public string? ResultMessage => _data.ResultMessage;

    /// <inheritdoc />
    public Guid TenantId => _data.TenantId;

    /// <inheritdoc />
    public Guid? SubjectId => _data.SubjectId;

    /// <inheritdoc />
    public DateTimeOffset? DueAt => _data.DueAt;

    /// <summary>
    /// Gets the underlying POCO data.
    /// </summary>
    internal ExecutionItem Data => _data;

    /// <summary>
    /// Creates the <see cref="ExecutionItem"/> POCO of an item a caller starts (FDW-9639): the caller's Id, its starting state, and its tree.
    /// </summary>
    /// <param name="start">What the caller states of the item.</param>
    /// <param name="parentId">The parent's Id, or null for a root.</param>
    /// <param name="rootId">The root of the item's tree.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <returns>The POCO, in the starting state and not yet timed.</returns>
    internal static ExecutionItem StartPoco(ExecutionItemStart start, Guid? parentId, Guid rootId, Guid tenantId) => new()
    {
        Id = start.Id,
        ParentExecutionItemId = parentId,
        RootExecutionItemId = rootId,
        ItemType = start.ItemType.Name,
        Name = start.Name,
        State = start.StartingState.Name,
        CorrelationId = start.CorrelationId,
        TriggerSource = start.TriggerSource,
        Parameters = start.Parameters is { Count: > 0 } parameters ? JsonSerializer.Serialize(parameters) : null,
        CreatedAt = DateTimeOffset.UtcNow,
        TenantId = tenantId,
        SubjectId = start.SubjectId,
        DueAt = start.DueAt
    };

    /// <summary>
    /// Copies a held item into a POCO a change writes (FDW-9639). Why a copy and not the item read: a held item is not read again, and the change writes only
    /// the fields it names, so the copy carries what the change starts from.
    /// </summary>
    /// <param name="item">The item as the caller holds it.</param>
    /// <param name="tenantId">The tenant the caller holds it in.</param>
    /// <returns>The POCO.</returns>
    internal static ExecutionItem PocoOf(IExecutionItem item, Guid tenantId) => new()
    {
        Id = item.Id,
        ParentExecutionItemId = item.ParentId,
        RootExecutionItemId = item.RootId,
        ItemType = item.ItemType.Name,
        Name = item.Name,
        State = item.State.Name,
        CorrelationId = item.CorrelationId,
        TriggerSource = item.TriggerSource,
        Parameters = item.Parameters.Count > 0 ? JsonSerializer.Serialize(item.Parameters) : null,
        CreatedAt = item.CreatedAt,
        StartedAt = item.StartedAt,
        CompletedAt = item.CompletedAt,
        ResultCode = item.ResultCode,
        ResultMessage = item.ResultMessage,
        TenantId = tenantId,
        SubjectId = item.SubjectId,
        DueAt = item.DueAt
    };

    /// <summary>
    /// Creates an <see cref="ExecutionItem"/> POCO from parameters.
    /// </summary>
    public static ExecutionItem CreatePoco(
        IExecutionItemType itemType,
        string name,
        Guid? parentId,
        Guid rootId,
        Guid tenantId,
        Guid? subjectId,
        DateTimeOffset? dueAt,
        string? correlationId,
        string? triggerSource,
        IReadOnlyDictionary<string, object?>? parameters)
    {
        string? parametersJson = null;
        if (parameters != null && parameters.Count > 0)
        {
            parametersJson = JsonSerializer.Serialize(parameters);
        }

        return new ExecutionItem
        {
            Id = Guid.CreateVersion7(),
            ParentExecutionItemId = parentId,
            RootExecutionItemId = rootId,
            ItemType = itemType.Name,
            Name = name,
            State = ExecutionStateTypes.Scheduled.Name,
            CorrelationId = correlationId,
            TriggerSource = triggerSource,
            Parameters = parametersJson,
            CreatedAt = DateTimeOffset.UtcNow,
            TenantId = tenantId,
            SubjectId = subjectId,
            DueAt = dueAt
        };
    }
}
