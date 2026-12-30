using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;

namespace Fdw.Data.Sqlite;

/// <summary>
/// SQL dialect implementation for SQLite.
/// Emits <c>"identifier"</c> (double-quote) quoting, <c>LIMIT/OFFSET</c> paging, and <c>FALSE</c> as the
/// always-false predicate. SQLite has no schema namespace.
/// </summary>
/// <remarks>
/// <see cref="SqliteDialect"/> is a stateless singleton — always use <see cref="Instance"/>.
/// </remarks>
public sealed class SqliteDialect : ISqlDialect, IKeyListSpillDialect, IGatheringDialect
{
    /// <summary>
    /// Gets the singleton instance of <see cref="SqliteDialect"/>.
    /// </summary>
    public static readonly SqliteDialect Instance = new SqliteDialect();

    private SqliteDialect()
    {
    }

    /// <inheritdoc/>
    public string Name => "Sqlite";

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite has no schema namespace — all objects live in the attached database file.
    /// </remarks>
    public bool SupportsSchemaNamespace => false;

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite uses double-quote quoting: <c>"identifier"</c>. A double quote in the name is doubled.
    /// </remarks>
    public string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    /// <inheritdoc/>
    public string ParameterPrefix => "@";

    /// <inheritdoc/>
    /// <remarks>
    /// One JSON parameter and no table to make or drop: <c>json_each</c> reads the list as a set of values, and SQLite builds its own index for an IN subquery.
    /// </remarks>
    public KeyListSpillForm KeyListSpill(string uniqueId, string sourceTable, string columnName, string jsonParameter)
        => new(string.Empty, $"SELECT value FROM json_each({jsonParameter})", string.Empty);

    /// <inheritdoc/>
    public string KeyListJson(string columnName, IReadOnlyList<object?> values) => KeyListJsonWriter.Scalars(values);

    /// <inheritdoc/>
    public char LikeEscapeCharacter => '!';

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite reads <c>%</c> and <c>_</c> as wildcards.
    /// </remarks>
    public string LikeMetaCharacters => "%_";

    /// <inheritdoc/>
    public string PatternMatchOperator => "LIKE";

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite: <c>FALSE</c> (SQLite 3.23.0+, 2018).
    /// </remarks>
    public string AlwaysFalsePredicate => "FALSE";

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite: <c>TRUE</c> and <c>FALSE</c>, as <see cref="AlwaysFalsePredicate"/> writes it.
    /// </remarks>
    public string BooleanLiteral(bool value) => value ? "TRUE" : "FALSE";

    /// <inheritdoc/>
    /// <remarks>
    /// Emits SQLite syntax: <c>LIMIT m OFFSET n</c>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when <see cref="IPagingExpression.Skip"/> is negative or
    /// <see cref="IPagingExpression.Take"/> is zero or negative.
    /// </exception>
    public string BuildPagingClause(IPagingExpression paging)
    {
        if (paging.Skip < 0)
        {
            throw new ArgumentException(
                $"Paging Skip must be >= 0, but was {paging.Skip}.",
                nameof(paging));
        }

        if (paging.Take <= 0)
        {
            throw new ArgumentException(
                $"Paging Take must be > 0, but was {paging.Take}.",
                nameof(paging));
        }

        return $"LIMIT {paging.Take} OFFSET {paging.Skip}";
    }

    /// <inheritdoc/>
    /// <remarks>An ordered aggregate needs SQLite 3.44 or later.</remarks>
    public string GatheredText(string textColumn, string orderColumn)
        => $"group_concat({textColumn}, '' ORDER BY {orderColumn})";
}
