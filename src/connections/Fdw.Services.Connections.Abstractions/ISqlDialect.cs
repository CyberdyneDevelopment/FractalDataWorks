using Fdw.Data.Abstractions;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Defines the SQL dialect deltas for a specific database engine.
/// </summary>
/// <remarks>
/// <para>
/// Each SQL-family connection backend supplies an <see cref="ISqlDialect"/> singleton on its
/// path class. The shared <c>SqlDataCommandTranslatorBase</c> reads the dialect from the path
/// at translate-time and emits engine-specific SQL through these members — identifier quoting,
/// paging syntax, and the always-false predicate for empty-IN subqueries.
/// </para>
/// <para>
/// Qualified table names (schema.table, database.schema.table) are composed by the translator
/// from <see cref="QuoteIdentifier"/> and <see cref="SupportsSchemaNamespace"/>; no separate
/// method is needed on the dialect itself.
/// </para>
/// </remarks>
public interface ISqlDialect
{
    /// <summary>
    /// Gets the dialect name (e.g., "TSql", "PlPgSql", "Sqlite").
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets whether this dialect supports a schema namespace between the database name and the
    /// object name (e.g., SQL Server's <c>dbo</c>, PostgreSQL's <c>public</c>). SQLite has no
    /// schema namespace; <see cref="IDatabasePath.Schema"/> is null for schemaless dialects.
    /// </summary>
    bool SupportsSchemaNamespace { get; }

    /// <summary>
    /// Returns the dialect-specific quoted form of a single identifier part.
    /// For T-SQL: <c>[identifier]</c>; for PostgreSQL/SQLite: <c>"identifier"</c>.
    /// </summary>
    /// <param name="identifier">The bare identifier to quote (must not contain the quote characters).</param>
    string QuoteIdentifier(string identifier);

    /// <summary>
    /// Gets the parameter prefix for this dialect (e.g., <c>@</c> for T-SQL and PostgreSQL,
    /// <c>:</c> for Oracle).
    /// </summary>
    string ParameterPrefix { get; }

    /// <summary>
    /// Gets a SQL predicate that always evaluates to false, used as the body of empty-IN
    /// subqueries (e.g., <c>col IN (SELECT NULL WHERE 1 = 0)</c>).
    /// T-SQL: <c>1 = 0</c>; PostgreSQL/SQLite: <c>FALSE</c>.
    /// </summary>
    string AlwaysFalsePredicate { get; }

    /// <summary>
    /// Writes a boolean as the literal this dialect compares a boolean column with.
    /// T-SQL: <c>1</c> and <c>0</c>; PostgreSQL/SQLite: <c>TRUE</c> and <c>FALSE</c>.
    /// </summary>
    /// <param name="value">The boolean to write.</param>
    /// <returns>The literal, with no parameter.</returns>
    /// <remarks>
    /// Why a literal: a filtered index declared for a literal (<c>WHERE IsCurrent = 1</c>) can serve a predicate that states the same literal and cannot serve a
    /// parameter, so a read written <c>IsCurrent = @p0</c> goes through an index that holds other rows and locks them. A boolean has two values and is never
    /// text a caller supplies, so writing it as a literal is not an injection path.
    /// </remarks>
    string BooleanLiteral(bool value);

    /// <summary>
    /// Gets the character this dialect's LIKE is told (through an <c>ESCAPE</c> clause) to treat as the
    /// escape for a pattern metacharacter in the text being matched.
    /// </summary>
    /// <remarks>
    /// Stated by each dialect rather than assumed: some engines have a default escape, some have none, and
    /// an <c>ESCAPE</c> clause written the same way in every statement means the pattern text is read the
    /// same way in every engine. It must not be the single quote, which a SQL literal cannot hold bare.
    /// </remarks>
    char LikeEscapeCharacter { get; }

    /// <summary>
    /// Gets the characters, other than <see cref="LikeEscapeCharacter"/>, that this dialect's LIKE reads as
    /// pattern syntax and that therefore have to be escaped to match themselves.
    /// </summary>
    /// <remarks>
    /// T-SQL: <c>%</c>, <c>_</c> and <c>[</c> (a bracket opens a character set). PostgreSQL and SQLite:
    /// <c>%</c> and <c>_</c>. The wildcard a pattern operator adds around the escaped text is <c>%</c> in
    /// every one of them.
    /// </remarks>
    string LikeMetaCharacters { get; }

    /// <summary>
    /// Gets the operator this dialect's engine uses to match a pattern the way the filter operators'
    /// in-memory <c>Matches</c> does: ignoring case.
    /// </summary>
    /// <remarks>
    /// One meaning on every connection kind, so each engine says which of its operators has it. T-SQL and
    /// SQLite: <c>LIKE</c>, which ignores case under SQL Server's default collation and for SQLite's ASCII
    /// text. PostgreSQL: <c>ILIKE</c>, because its <c>LIKE</c> is case-sensitive. A database whose collation
    /// is case-sensitive is a fact about that database, not something this member can state.
    /// </remarks>
    string PatternMatchOperator { get; }

    /// <summary>
    /// Builds the dialect-specific paging clause from a paging expression.
    /// T-SQL: <c>OFFSET n ROWS FETCH NEXT m ROWS ONLY</c>;
    /// PostgreSQL/SQLite: <c>LIMIT m OFFSET n</c>.
    /// </summary>
    /// <param name="paging">The paging expression with Skip and Take values.</param>
    /// <returns>The complete paging clause SQL fragment.</returns>
    string BuildPagingClause(IPagingExpression paging);
}
