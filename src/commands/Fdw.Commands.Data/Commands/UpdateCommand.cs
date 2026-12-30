using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Commands.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data;

/// <summary>
/// Update command for modifying existing records (UPDATE operation).
/// Returns the number of affected rows.
/// </summary>
/// <typeparam name="T">The type of entity to update.</typeparam>
/// <remarks>
/// <para>
/// This command represents a universal UPDATE operation that works across all data sources.
/// Translators convert it to:
/// <list type="bullet">
/// <item>SQL: UPDATE statement with WHERE clause</item>
/// <item>REST: PUT/PATCH request</item>
/// <item>File: Update record</item>
/// <item>GraphQL: updateX mutation</item>
/// </list>
/// </para>
/// <para>
/// Example usage:
/// <code>
/// var call = DataUpdate.In&lt;Customer&gt;("CRM", "sales", "Customers")
///     .Where(c => c.Id).Equal(123)
///     .Value(updatedCustomer);
/// var result = await gateway.Execute&lt;int&gt;(call, ct);
/// </code>
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataCommands), "Update", RestrictToCurrentCompilation = true)]
public sealed class UpdateCommand<T> : DataCommandBase<int, T>, IFilterableCommand, ISoftDeletableCommand, IReturningCommand, IScopeNarrowableCommand, IStatedFieldsCommand, IRowSeekCommand
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateCommand{T}"/> class.
    /// </summary>
    /// <param name="data">The updated entity data.</param>
    public UpdateCommand(T data)
        : base("Update", data)
    {
        UpdateCommandLog<UpdateCommand<T>>.CommandCreated(NullLogger<UpdateCommand<T>>.Instance, typeof(T).Name);
    }

    /// <summary>
    /// Gets or sets the filter expression (WHERE clause for update).
    /// Determines which records to update.
    /// </summary>
    public IFilterExpression? Filter { get; init; }

    /// <summary>
    /// Gets or sets the soft-delete options. When set, the update also flags the matching rows deleted (the
    /// configured flag column, and optionally a deleted-at column) in the same statement.
    /// </summary>
    public SoftDeleteOptions? SoftDelete { get; init; }

    /// <inheritdoc />
    public IReadOnlyList<string>? ReturnColumns { get; init; }

    /// <summary>
    /// Gets the fields the update sets (FDW-8698): a translator writes exactly these. A record a read returned states them, since its read may have withheld
    /// a field that writing it back whole would set to its default. Left unstated, the update is refused when its record carries such a field (<see cref="UpdateScope"/>).
    /// </summary>
    public IReadOnlyList<string>? Sets { get; init; }

    /// <summary>
    /// Gets the fields the update selects by column list, datum type list or all, and what it does with a null value (FDW-8719). Left unstated, the update
    /// is as <see cref="Sets"/> and <see cref="UpdateScope"/> say; stated together with <see cref="Sets"/> it is refused.
    /// </summary>
    public UpdateFieldSelection? Selection { get; init; }

    /// <inheritdoc />
    public bool SeeksRows { get; init; }

    /// <inheritdoc />
    /// <remarks>The copy updates the same data with the same soft-delete, returned columns, seek and metadata (FDW-5069).</remarks>
    public IDataCommand NarrowedTo(IFilterExpression scope) => new UpdateCommand<T>(Data)
    {
        Filter = ScopedFilter.And(scope, Filter),
        SoftDelete = SoftDelete,
        ReturnColumns = ReturnColumns,
        Sets = Sets,
        Selection = Selection,
        SeeksRows = SeeksRows,
        Metadata = Metadata,
    };
}
