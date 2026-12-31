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
/// Delete command for removing records (DELETE operation).
/// Returns the number of affected rows.
/// </summary>
/// <remarks>
/// <para>
/// This command represents a universal DELETE operation that works across all data sources.
/// Translators convert it to:
/// <list type="bullet">
/// <item>SQL: DELETE statement with WHERE clause</item>
/// <item>REST: DELETE request</item>
/// <item>File: Remove records</item>
/// <item>GraphQL: deleteX mutation</item>
/// </list>
/// </para>
/// <para>
/// Example usage:
/// <code>
/// var call = DataDelete.From("CRM", "sales", "Customers")
///     .Where("IsActive", false)
///     .Build();
/// var result = await gateway.Execute&lt;int&gt;(call, ct);
/// </code>
/// </para>
/// <para>
/// A delete names the rows it removes with <see cref="Filter"/>, flags rows with <see cref="SoftDelete"/>, or empties the
/// container only when <see cref="AllRows"/> is set (FDW-3660). One with none of these is refused by every translator
/// (<see cref="DeleteScope"/>), so no connection sends a delete with no condition by accident.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataCommands), "Delete", RestrictToCurrentCompilation = true)]
public sealed class DeleteCommand : DataCommandBase<int>, IDeleteScopeCommand, ISoftDeletableCommand, IScopeNarrowableCommand
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteCommand"/> class.
    /// </summary>
    public DeleteCommand()
        : base("Delete")
    {
        DeleteCommandLog<DeleteCommand>.CommandCreated(NullLogger<DeleteCommand>.Instance);
    }

    /// <summary>
    /// Gets or sets the filter expression (WHERE clause for delete).
    /// Determines which records to delete.
    /// </summary>
    public IFilterExpression? Filter { get; init; }

    /// <summary>
    /// Gets a value indicating whether the caller asked to remove every row of the container. A delete with no
    /// <see cref="Filter"/> and no <see cref="SoftDelete"/> is refused unless this is set, and one with a filter is refused
    /// when it is (FDW-3660).
    /// </summary>
    public bool AllRows { get; init; }

    /// <inheritdoc />
    bool IDeleteScopeCommand.FlagsRows => SoftDelete is not null;

    /// <summary>
    /// Gets or sets the soft-delete options. When set, matching rows are flagged deleted (the configured
    /// flag column, and optionally a deleted-at column) instead of removed; the rows are those the
    /// <see cref="Filter"/> matches and, when the options carry a source set, the keys absent from it.
    /// </summary>
    public SoftDeleteOptions? SoftDelete { get; init; }

    /// <inheritdoc />
    /// <remarks>
    /// A delete of every row narrowed to a scope deletes the scope's rows: <see cref="AllRows"/> is cleared and the scope is its filter, so the
    /// copy still states which rows it deletes (DeleteScope). Soft-delete and metadata are kept (FDW-5069).
    /// </remarks>
    public IDataCommand NarrowedTo(IFilterExpression scope) => new DeleteCommand
    {
        Filter = ScopedFilter.And(scope, Filter),
        AllRows = false,
        SoftDelete = SoftDelete,
        Metadata = Metadata,
    };
}
