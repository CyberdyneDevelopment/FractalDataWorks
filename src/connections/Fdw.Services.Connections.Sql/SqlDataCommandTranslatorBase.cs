using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// Shared base class for SQL-family data command translators.
/// Provides dialect-parameterized WHERE, ORDER BY, and parameter helpers
/// that work across any SQL dialect (T-SQL, PlPgSql, SQLite).
/// </summary>
/// <typeparam name="TCommand">The ADO.NET command type (e.g., <c>SqlCommand</c>,
/// <c>NpgsqlCommand</c>, <c>SqliteCommand</c>).</typeparam>
/// <remarks>
/// <para>
/// Concrete backends derive from this class and supply backend-specific helpers
/// (e.g., <c>CreateCommand</c> and <c>AddParameter</c>) on their own intermediate base
/// (e.g., <c>MsSqlDataCommandTranslatorBase</c>). All WHERE-clause building, ORDER BY
/// construction, column-name validation, and paging are implemented once here,
/// parameterized by an <see cref="ISqlDialect"/> that is threaded from the
/// <see cref="IDatabasePath"/> at translate-time.
/// </para>
/// <para>
/// <strong>No fallbacks.</strong> If the container's path is not an
/// <see cref="IDatabasePath"/>, the translator returns a fail-loud error result.
/// The dialect is always derived from the path — never defaulted.
/// </para>
/// </remarks>
public abstract partial class SqlDataCommandTranslatorBase<TCommand> : DataCommandTranslatorBase<TCommand>, IQueryCapability
{
    /// <summary>
    /// Initializes a new instance of <see cref="SqlDataCommandTranslatorBase{TCommand}"/>.
    /// </summary>
    /// <param name="name">The translator name (must match the <c>[TypeOption]</c> attribute value).</param>
    /// <param name="domainName">The domain name for this translator (e.g., "MsSql", "PostgreSql", "Sqlite").</param>
    protected SqlDataCommandTranslatorBase(string name, string domainName)
        : base(name, domainName)
    {
    }

    /// <summary>
    /// Translates a command for a connection that states how many parameters a key list may carry before it goes to a table (FDW-4267).
    /// </summary>
    /// <remarks>
    /// Runs <see cref="DataCommandTranslatorBase{TCommand}.Translate(IDataCommand, IStorageContainer, ILogger, CancellationToken)"/> inside a
    /// <see cref="KeyListSpillScope"/>; a key list with more values than the setting is carried as one JSON parameter and joined through the dialect's own form,
    /// and the finished command is wrapped with the statements that form needs. This is the only way a connection translates: it binds its setting to its translators.
    /// </remarks>
    /// <param name="command">The data command to translate.</param>
    /// <param name="container">The container with schema metadata.</param>
    /// <param name="settings">The setting of the connection that asked.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The translated command.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result<TCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        TranslationSettings settings,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var scope = KeyListSpillScope.Begin(settings, container.Path is IDatabasePath path ? SqlNames.QualifiedTable(path) : null);
        var translated = await Translate(command, container, logger, cancellationToken).ConfigureAwait(false);
        if (translated.HasSucceeded(out var translatedValue) && translatedValue is { } built && scope.HasStatements)
        {
            WrapStatement(built, string.Concat(scope.Before), string.Concat(scope.After));
        }

        return translated;
    }

    /// <summary>
    /// Puts the statements a key-list table needs before and after the finished command (FDW-4267).
    /// </summary>
    /// <remarks>
    /// Only a dialect whose form needs statements around the main one (SQL Server's temporary table) calls this, and the translator base of that provider
    /// overrides it. The base states no way to rewrite a provider's command, so a form that needs one for a provider that gave none stops here.
    /// </remarks>
    /// <param name="command">The translated command.</param>
    /// <param name="before">The statements to put in front of it.</param>
    /// <param name="after">The statements to put after it.</param>
    protected virtual void WrapStatement(TCommand command, string before, string after)
        => throw new InvalidOperationException(
            $"{GetType().Name} cannot put statements around its command, and the dialect's key-list form needs them: {before}");

    // -----------------------------------------------------------------------
    // Shared helpers — called by per-command translators
    // -----------------------------------------------------------------------

    /// <summary>
    /// Extracts input data from a data command via <see cref="IDataCommandWithInput"/>.
    /// </summary>
    protected static object? GetCommandData(IDataCommand command)
    {
        if (command is IDataCommandWithInput commandWithInput)
            return commandWithInput.InputData;
        return null;
    }

    /// <summary>
    /// Adds parameters from a POCO object's properties to the command.
    /// Only properties matching the supplied field names are included.
    /// </summary>
    /// <param name="data">The source data object.</param>
    /// <param name="fieldNames">The field names to extract from <paramref name="data"/>.</param>
    /// <param name="addParam">
    /// Delegate that adds a named parameter to the underlying command.
    /// Receives the parameter name WITHOUT the SQL prefix (e.g., <c>FieldName</c>, not <c>@FieldName</c>).
    /// Typically <c>(n, v) => AddParameter(command, n, v)</c>.
    /// </param>
    protected static void AddParametersFromObject(object data, IEnumerable<string> fieldNames, Action<string, object?> addParam)
    {
        var type = data.GetType();
        foreach (var fieldName in fieldNames)
        {
            var property = type.GetProperty(fieldName);
            if (property != null)
                addParam(fieldName, property.GetValue(data));
        }
    }

    /// <summary>
    /// Adds one parameter per field name from the matching property on <paramref name="data"/>,
    /// passing each property's declared type alongside its value.
    /// </summary>
    /// <param name="data">The object whose properties supply the parameter values.</param>
    /// <param name="fieldNames">The field names to bind; a name with no matching property is skipped.</param>
    /// <param name="addParam">
    /// Delegate that adds a named parameter to the underlying command. Receives the parameter name
    /// WITHOUT the SQL prefix, the property's value, and the property's declared type, so a driver can
    /// type a null value by what the property holds rather than leaving it untyped.
    /// </param>
    protected static void AddParametersFromObject(object data, IEnumerable<string> fieldNames, Action<string, object?, Type> addParam)
    {
        var type = data.GetType();
        foreach (var fieldName in fieldNames)
        {
            var property = type.GetProperty(fieldName);
            if (property != null)
                addParam(fieldName, property.GetValue(data), property.PropertyType);
        }
    }

    /// <summary>
    /// Builds the dialect-correct fully-qualified table name from a database path: <see cref="SqlNames.QualifiedTable"/>.
    /// </summary>
    /// <param name="path">The database path providing the three-part name and dialect.</param>
    protected static string BuildQualifiedTableName(IDatabasePath path) => SqlNames.QualifiedTable(path);

    /// <summary>
    /// Builds the schema-qualified (no database segment) table name.
    /// Used for operations like bulk-copy destination where the database is implied.
    /// Returns just the quoted object name for schemaless dialects (e.g., SQLite).
    /// </summary>
    /// <param name="path">The database path providing the schema/object name and dialect.</param>
    protected static string BuildSchemaQualifiedTableName(IDatabasePath path)
    {
        var dialect = path.Dialect;
        var quotedObject = dialect.QuoteIdentifier(path.ObjectName);

        if (!dialect.SupportsSchemaNamespace || string.IsNullOrEmpty(path.Schema))
            return quotedObject;

        return $"{dialect.QuoteIdentifier(path.Schema)}.{quotedObject}";
    }

    /// <summary>
    /// Validates that a column/identifier name is safe against SQL injection.
    /// Only alphanumeric characters and underscores are allowed; must start with a letter or underscore.
    /// </summary>
    protected static bool IsValidColumnName(string columnName) => SqlWhereBuilder.IsValidColumnName(columnName);

    /// <summary>
    /// Builds a parameterized SQL WHERE clause from a hierarchical filter expression.
    /// All values are parameterized — zero SQL injection risk. Column names are validated.
    /// </summary>
    /// <param name="filter">The filter expression.</param>
    /// <param name="dialect">The SQL dialect for identifier quoting and predicate constants.</param>
    /// <param name="addParam">
    /// Delegate that adds a named parameter to the underlying command.
    /// Receives the parameter name WITHOUT the SQL prefix (e.g., <c>p0</c>, not <c>@p0</c>).
    /// Typically <c>(n, v) => AddParameter(command, n, v)</c>.
    /// </param>
    /// <param name="primaryTableQualifier">
    /// When non-null (a JOIN is present), unqualified columns are qualified with this table name
    /// and dotted columns (<c>Parent.Col</c>) are qualified with their stated table.
    /// Null preserves single-table behaviour (bare quoted column).
    /// </param>
    /// <param name="parameterPrefix">
    /// The FULL SQL parameter prefix including the driver's marker character
    /// (e.g., <c>@</c> for default, <c>@where_</c> to namespace WHERE parameters
    /// when SET parameters are added with a different prefix). Default is <c>@</c>.
    /// </param>
    /// <param name="related">
    /// What the statement reads besides its own table; with it the filter can hold related rows conditions. Without it such a condition is refused.
    /// </param>
    /// <returns>
    /// The SQL WHERE clause body (without the <c>WHERE</c> keyword), or
    /// <see cref="string.Empty"/> when the filter is empty.
    /// </returns>
    protected static string BuildWhereClause(
        IFilterExpression filter,
        ISqlDialect dialect,
        Action<string, object?> addParam,
        string? primaryTableQualifier = null,
        string parameterPrefix = "@",
        SqlRelatedTables? related = null)
    {
        if (filter?.Root == null)
            return string.Empty;

        var context = new SqlBuildContext(dialect, addParam, parameterPrefix, primaryTableQualifier) { Related = related };
        return SqlWhereBuilder.BuildNode(filter.Root, context);
    }

    /// <summary>
    /// Builds an ORDER BY clause from an ordering expression using the supplied dialect for quoting.
    /// </summary>
    /// <param name="ordering">The ordering expression.</param>
    /// <param name="dialect">The SQL dialect for identifier quoting.</param>
    /// <returns>The ORDER BY body SQL (without the <c>ORDER BY</c> keyword).</returns>
    protected static string BuildOrderByClause(IOrderingExpression ordering, ISqlDialect dialect)
    {
        var clauses = new List<string>();
        foreach (var field in ordering.OrderedFields)
        {
            if (!IsValidColumnName(field.PropertyName))
            {
                throw new ArgumentException(
                    $"Invalid ORDER BY field name '{field.PropertyName}'. Only alphanumeric characters and underscores allowed.",
                    nameof(ordering));
            }

            var direction = field.Direction.IsAscending ? "ASC" : "DESC";
            clauses.Add($"{dialect.QuoteIdentifier(field.PropertyName)} {direction}");
        }

        return string.Join(", ", clauses);
    }

    /// <summary>
    /// The first identifier a command's joins name that is not a plain name, or null when every one is (FDW-4991): each join's target and
    /// source container and both columns of each of its conditions.
    /// </summary>
    /// <param name="joins">The command's joins.</param>
    /// <returns>The first identifier <see cref="IsValidColumnName"/> refuses, or null.</returns>
    /// <remarks>
    /// Why before anything is written: a join's names are put into the statement as identifiers, not parameters, so each must be a plain
    /// name (SQL injection prevention). Checked once here, so a translator answers a bad one with its own coded refusal rather than a throw.
    /// </remarks>
    protected static string? InvalidJoinIdentifier(IReadOnlyList<IJoinExpression> joins)
    {
        foreach (var join in joins)
        {
            if (!IsValidColumnName(join.TargetContainerName))
                return join.TargetContainerName;
            if (join.SourceContainerName is { } source && !IsValidColumnName(source))
                return source;
            if (join.Gathered is { } gathered && InvalidGatheredIdentifier(gathered) is { } invalidGathered)
                return invalidGathered;

            foreach (var (left, right) in join.JoinConditions)
            {
                if (!IsValidColumnName(left))
                    return left;
                if (!IsValidColumnName(right))
                    return right;
            }
        }

        return null;
    }

    /// <summary>
    /// Describes the first join of a query this translator cannot write (FDW-5099), or returns <see langword="null"/> when it can write
    /// every one.
    /// </summary>
    /// <param name="joins">The command's joins.</param>
    /// <param name="containerName">The queried container, for the message.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// <c>JoinTypeNotRecognised</c> for a join type no <see cref="JoinTypes"/> option is named, <c>JoinTypeNotPerformed</c> for an option
    /// no SQL join keyword states (None), <c>JoinConditionsDoNotFit</c> for a join on a condition with none or a join of every row with every
    /// row (Cross) with some, or <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// Why before anything is written: the statement states each join by its option's own <see cref="IJoinType.SqlKeyword"/>, never by the
    /// text the join carries, so a join type is never put into SQL as given (SQL injection prevention), and one the statement cannot state
    /// is refused rather than written as some other join.
    /// </remarks>
    [ReturnsResultCodes(22040)]
    [ReturnsResultCodeRange(22030, 22032)]
    protected static IGenericMessage? JoinRefusal(IReadOnlyList<IJoinExpression> joins, string containerName, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        if (JoinNameCollision(joins, containerName, logger) is { } collision)
            return collision;

        foreach (var join in joins)
        {
            var kind = StatedJoinType.Of(join.JoinType);
            if (ReferenceEquals(kind, JoinTypes.NotFound))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTypeNotRecognised(logger, containerName, join.JoinType, PerformedJoinTypeNames());
            if (!StatedJoinType.PerformedInSql(kind))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTypeNotPerformed(logger, containerName, kind.Name, PerformedJoinTypeNames());
            if (kind.RequiresConditions == (join.JoinConditions.Count == 0))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinConditionsDoNotFit(logger, containerName, kind.Name, join.JoinConditions.Count);
        }

        return null;
    }

    // The join types an SQL statement can state, for a refusal's message.
    private static string PerformedJoinTypeNames() => string.Join(", ", JoinTypes.All().Where(StatedJoinType.PerformedInSql).Select(kind => kind.Name));

    /// <summary>
    /// Writes one join of a query (FDW-5099): its option's own SQL keyword and the target, then, for a join on a condition, <c>ON</c> each
    /// condition, the left column qualified with the container the join continues from (the primary table unless the join names one).
    /// </summary>
    /// <param name="join">A join <see cref="JoinRefusal"/> accepted.</param>
    /// <param name="targetQuoted">The target table, quoted and qualified as the dialect writes it.</param>
    /// <param name="primaryTable">The queried (primary) table.</param>
    /// <param name="dialect">The SQL dialect for quoting.</param>
    /// <returns>The join clause with its leading space.</returns>
    protected static string JoinClause(IJoinExpression join, string targetQuoted, string primaryTable, ISqlDialect dialect)
    {
        var kind = StatedJoinType.Of(join.JoinType);
        if (!kind.RequiresConditions)
            return $" {kind.SqlKeyword} {targetQuoted}";

        var leftTable = join.SourceContainerName is { } joinedSource ? joinedSource : primaryTable;
        return $" {kind.SqlKeyword} {targetQuoted} ON " + JoinKeys(join, leftTable, join.TargetContainerName, dialect);
    }

    // The ON clause's text: each key condition, the left column under the table the join continues from and the right under the name the target is joined as.
    private static string JoinKeys(IJoinExpression join, string leftTable, string rightTable, ISqlDialect dialect)
        => string.Join(" AND ", join.JoinConditions.Select(condition =>
            $"{dialect.QuoteIdentifier(leftTable)}.{dialect.QuoteIdentifier(condition.LeftField)} = {dialect.QuoteIdentifier(rightTable)}.{dialect.QuoteIdentifier(condition.RightField)}"));

    /// <summary>
    /// The ORDER BY and paging clauses of a joined SELECT (FDW-4991): each ordered column qualified as the WHERE clause qualifies it, a bare
    /// one with the primary table and a dotted <c>Container.Col</c> with its own.
    /// </summary>
    /// <param name="ordering">The command's ordering, if any.</param>
    /// <param name="paging">The command's paging, if any.</param>
    /// <param name="dialect">The SQL dialect for quoting and the paging clause.</param>
    /// <param name="primaryTableQualifier">The primary table's name, which a bare column belongs to.</param>
    /// <returns>
    /// The clauses to append after the WHERE clause, each with its leading space, or <see cref="string.Empty"/> when the command neither
    /// orders nor pages; <c>Refused</c> when it pages and states no order. A join has no one declared order to page by: the primary
    /// container's key is not unique once a join repeats its rows, so the order is the caller's to state and none is guessed.
    /// </returns>
    protected static (bool Refused, string Clauses) BuildJoinedOrderAndPaging(
        IOrderingExpression? ordering, IPagingExpression? paging, ISqlDialect dialect, string primaryTableQualifier)
    {
        var ordered = ordering?.OrderedFields is { Count: > 0 } fields ? fields : null;
        if (ordered is null)
            return paging is null ? (false, string.Empty) : (true, string.Empty);

        var clauses = string.Join(", ", ordered.Select(field =>
            $"{SqlWhereBuilder.QualifyColumn(field.PropertyName, dialect, primaryTableQualifier)} {(field.Direction.IsAscending ? "ASC" : "DESC")}"));
        return (false, paging is null ? $" ORDER BY {clauses}" : $" ORDER BY {clauses} {dialect.BuildPagingClause(paging)}");
    }

    /// <inheritdoc />
    /// <remarks>
    /// SQL expresses all three: the filter becomes WHERE, the ordering ORDER BY, and the page the
    /// dialect's own paging clause — OFFSET/FETCH on SQL Server, LIMIT elsewhere. Every operator in
    /// FilterOperators carries a SqlOperator, so there is no condition this cannot put in a WHERE.
    /// </remarks>
    public virtual bool CanExpressFilter(IFilterExpression filter) => true;

    /// <inheritdoc />
    public virtual bool CanExpressOrdering(IOrderingExpression ordering) => true;

    /// <inheritdoc />
    public virtual bool CanExpressPaging(IPagingExpression paging) => true;
}
