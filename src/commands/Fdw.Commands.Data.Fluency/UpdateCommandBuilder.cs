using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Timeouts;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Commands.Data.Extensions;

/// <summary>
/// Builder for update commands with fluent filter construction.
/// The terminal method <see cref="Value"/> returns a <see cref="DataGatewayCall"/> that bundles
/// the address-free command with its <see cref="DataStoreTarget"/>.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
public class UpdateCommandBuilder<T>
{
    private readonly string _containerName;
    private string? _dataStoreName;
    private string? _pathName;
    private string[]? _returnColumns;
    private string[]? _sets;
    private UpdateFieldSelection? _selection;
    private bool _seeksRows;
    private readonly Stack<FilterGroupBuilder> _groupStack = new();
    private FilterGroupBuilder? _rootGroup;
    private readonly Dictionary<string, object> _metadata = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateCommandBuilder{T}"/> class.
    /// </summary>
    /// <param name="containerName">The container name.</param>
    public UpdateCommandBuilder(string containerName)
    {
        _containerName = containerName;
    }

    /// <summary>
    /// Gives the update a command timeout of its own, which every connection kind applies over its own (FDW-3324).
    /// </summary>
    /// <param name="timeout">The timeout, longer than zero.</param>
    /// <param name="owner">Who sets the limit, in the words a failure uses, for example <c>secret manager 'MsSqlSecrets'</c>.</param>
    /// <returns>The builder for method chaining.</returns>
    public UpdateCommandBuilder<T> CommandTimeout(TimeSpan timeout, string owner)
    {
        CommandTimeoutPolicy.Set(_metadata, timeout, owner);
        return this;
    }

    /// <summary>
    /// Specifies the DataStore name for container resolution (required).
    /// </summary>
    /// <param name="dataStoreName">The DataStore name.</param>
    /// <returns>The builder for method chaining.</returns>
    public UpdateCommandBuilder<T> DataStore(string dataStoreName)
    {
        _dataStoreName = dataStoreName;
        return this;
    }

    /// <summary>
    /// Specifies the path name within the DataStore (e.g., schema name) (required).
    /// </summary>
    /// <param name="pathName">The path name.</param>
    /// <returns>The builder for method chaining.</returns>
    public UpdateCommandBuilder<T> Path(string pathName)
    {
        _pathName = pathName;
        return this;
    }

    /// <summary>
    /// Add a WHERE condition with a specific operator.
    /// </summary>
    public UpdateCommandBuilder<T> Where(string propertyName, IFilterOperator @operator, object? value)
    {
        var condition = new FilterCondition
        {
            PropertyName = propertyName,
            Operator = @operator,
            Value = value
        };

        if (_groupStack.Count > 0)
        {
            _groupStack.Peek().Nodes.Add(condition);
        }
        else
        {
            if (_rootGroup == null)
            {
                _rootGroup = new FilterGroupBuilder { Operator = LogicalOperator.And };
            }
            _rootGroup.Nodes.Add(condition);
        }

        return this;
    }

    /// <summary>
    /// Add an equality WHERE condition (operator = Equal).
    /// </summary>
    public UpdateCommandBuilder<T> Where(string propertyName, object? value)
    {
        return Where(propertyName, new EqualOperator(), value);
    }

    /// <summary>
    /// Begin a new AND group: (condition1 AND condition2 AND ...)
    /// Must call EndGroup() to close.
    /// </summary>
    public UpdateCommandBuilder<T> BeginAndGroup()
    {
        var newGroup = new FilterGroupBuilder { Operator = LogicalOperator.And };
        _groupStack.Push(newGroup);
        return this;
    }

    /// <summary>
    /// Begin a new OR group: (condition1 OR condition2 OR ...)
    /// Must call EndGroup() to close.
    /// </summary>
    public UpdateCommandBuilder<T> BeginOrGroup()
    {
        var newGroup = new FilterGroupBuilder { Operator = LogicalOperator.Or };
        _groupStack.Push(newGroup);
        return this;
    }

    /// <summary>
    /// End the current group started by BeginAndGroup() or BeginOrGroup().
    /// </summary>
    public UpdateCommandBuilder<T> EndGroup()
    {
        if (_groupStack.Count == 0)
        {
            throw new InvalidOperationException("No group to end. Call BeginAndGroup() or BeginOrGroup() first.");
        }

        var completedGroup = _groupStack.Pop();

        // A group that closes holding no conditions is no condition (FDW-2808): adding it would leave an empty group as a node, which
        // renders as nothing and is still written as a WHERE with nothing after it. A parent that is left empty is dropped the same way
        // when it closes.
        if (completedGroup.Nodes.Count == 0)
        {
            return this;
        }

        if (_groupStack.Count == 0)
        {
            // The root is always an AND group and a group that closes at the top level is one of its nodes, so a condition written after an
            // OR group is ANDed with it, not added to it as one more alternative (FDW-1307).
            if (_rootGroup == null)
            {
                _rootGroup = new FilterGroupBuilder { Operator = LogicalOperator.And };
            }

            _rootGroup.Nodes.Add(completedGroup.Build());
        }
        else
        {
            _groupStack.Peek().Nodes.Add(completedGroup.Build());
        }

        return this;
    }

    /// <summary>
    /// Names the columns to return for each row written (a generated key, a column default). The call then answers
    /// <c>IReadOnlyList&lt;IReadOnlyDictionary&lt;string, object?&gt;&gt;</c>, one dictionary for each row, instead of a row count.
    /// </summary>
    /// <param name="columns">The column names; each must be declared by the container.</param>
    /// <returns>This builder.</returns>
    public UpdateCommandBuilder<T> Returning(params string[] columns)
    {
        _returnColumns = columns;
        return this;
    }

    /// <summary>
    /// States the fields the update sets (FDW-8698): only these are written. A record a read returned states them, since its read may have withheld a
    /// field that writing it back whole would set to its default.
    /// </summary>
    /// <param name="fields">The field names; each must be a field an update can set and carried by the record.</param>
    /// <returns>This builder.</returns>
    public UpdateCommandBuilder<T> Sets(params string[] fields)
    {
        _sets = fields;
        return this;
    }

    /// <summary>
    /// Selects the fields the update writes by column list, datum type list or all, and says what it does with a null value (FDW-8719). Not stated together
    /// with <see cref="Sets"/>.
    /// </summary>
    /// <param name="selection">The selection; its null handling has no default.</param>
    /// <returns>This builder.</returns>
    public UpdateCommandBuilder<T> Selecting(UpdateFieldSelection selection)
    {
        _selection = selection;
        return this;
    }

    /// <summary>
    /// Requires an index seek on the filter's key (<see cref="IRowSeekCommand.SeeksRows"/>, FDW-10448).
    /// </summary>
    /// <returns>This builder.</returns>
    public UpdateCommandBuilder<T> SeekingRows()
    {
        _seeksRows = true;
        return this;
    }

    /// <summary>
    /// Builds and returns a <see cref="DataGatewayCall"/> containing the update command
    /// and its <see cref="DataStoreTarget"/> address.
    /// </summary>
    /// <param name="entity">The entity data to update with.</param>
    /// <exception cref="InvalidOperationException">Thrown when DataStore or Path is not specified, or a filter group is still open.</exception>
    public DataGatewayCall Value(T entity)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
            throw new InvalidOperationException("DataStore must be specified. Call DataStore() before Value().");
        if (string.IsNullOrWhiteSpace(_pathName))
            throw new InvalidOperationException("Path must be specified. Call Path() before Value().");
        // A condition written inside a group reaches the filter only when EndGroup() closes that group, so building with a group still
        // open would drop its conditions: a Delete or Update would reach every row and a Query would return every row (FDW-3598).
        if (_groupStack.Count > 0)
            throw new InvalidOperationException($"{_groupStack.Count} filter group(s) still open. Call EndGroup() for each BeginAndGroup() or BeginOrGroup() before Value().");

        IFilterExpression? filter = null;

        if (_rootGroup != null)
        {
            IFilterNode? root;

            if (_rootGroup.Nodes.Count == 1)
            {
                root = _rootGroup.Nodes[0];
            }
            else if (_rootGroup.Nodes.Count > 1)
            {
                root = _rootGroup.Build();
            }
            else
            {
                root = null;
            }

            if (root != null)
            {
                filter = new FilterExpression { Root = root };
            }
        }

        var command = new UpdateCommand<T>(entity) { Filter = filter, ReturnColumns = _returnColumns, Sets = _sets, Selection = _selection, SeeksRows = _seeksRows, Metadata = new Dictionary<string, object>(_metadata, StringComparer.OrdinalIgnoreCase) };
        return new DataGatewayCall(command, new DataStoreTarget(_dataStoreName, _pathName, _containerName));
    }

    /// <summary>
    /// Mutable builder for FilterGroup during construction.
    /// </summary>
    private sealed class FilterGroupBuilder
    {
        public required LogicalOperator Operator { get; init; }
        public List<IFilterNode> Nodes { get; } = new();

        public FilterGroup Build()
        {
            return new FilterGroup
            {
                Operator = Operator,
                Nodes = Nodes
            };
        }
    }
}
