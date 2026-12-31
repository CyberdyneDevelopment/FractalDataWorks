using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.PostgreSql.Logging;
using Fdw.Data.PostgreSql.Results;
using Fdw.Data.PostgreSql.Translators;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Fdw.Services.Connections.Sql;

namespace Fdw.Data.PostgreSql;

/// <summary>
/// Translates QueryCommand to PostgreSQL SELECT statement.
/// </summary>
/// <remarks>
/// <para>
/// Builds PostgreSQL SELECT statements with:
/// <list type="bullet">
/// <item>SELECT clause - field projection or SELECT *</item>
/// <item>FROM clause - from container's physical name with double-quoted identifiers</item>
/// <item>WHERE clause - from Filter expression</item>
/// <item>ORDER BY clause - from Ordering expression</item>
/// <item>LIMIT/OFFSET clause - from Paging expression (PostgreSQL native syntax)</item>
/// </list>
/// </para>
/// </remarks>
[TypeOption(typeof(PostgreSqlDataCommandTranslators), "Query", RestrictToCurrentCompilation = true)]
public sealed class PostgreSqlQueryTranslator : PostgreSqlDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlQueryTranslator"/> class.
    /// </summary>
    public PostgreSqlQueryTranslator()
        : base("Query")
    {
    }

    /// <summary>
    /// Base Translate - dispatches to typed overload or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<NpgsqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IQueryCommand queryCommand)
        {
            return Translate(queryCommand, container, logger.ForOwner<PostgreSqlQueryTranslator>(), cancellationToken);
        }

        return Task.FromResult<Result<NpgsqlCommand>>(
            Failure.From(PostgreSqlTranslatorLog<PostgreSqlQueryTranslator>.InvalidCommandType(
                    logger.ForOwner<PostgreSqlQueryTranslator>(),
                    "PostgreSqlQueryTranslator",
                    "IQueryCommand",
                    command.GetType().Name)));
    }

    /// <summary>
    /// Translates an IQueryCommand to a PostgreSQL SELECT statement.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static - overload resolution pattern requires instance method")]
    [ConventionOverride(MaxCyclomaticComplexity = 22)]  // Why: container/path validation + UNION and JOIN dispatch + projection-empty guard pushes branches over the default 15.
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<NpgsqlCommand>> Translate(
        IQueryCommand command,
        IStorageContainer container,
        ILogger<PostgreSqlQueryTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("ContainerNull"), logger));
            }

            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("InvalidContainerPath"), logger));
            }

            // The fields this command returns: each field's datum type decides, given what the command
            // states (FDW-988).
            var returnedFieldNames = container.Schema
                .GetReturnedFields(command.ReturnedDatumTypes, command.LeftOutDatumTypes)
                .Select(f => f.Name)
                .ToList();

            if (command.Projection?.PropertyNames?.Count is not > 0
                && command.Projection?.Fields.Any(f => f.SourceContainer != null) != true
                && returnedFieldNames.Count == 0
                && command.Joins is not { Count: > 0 })
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("NoFieldsToProject"), logger));
            }

            // A claim (FDW-9487) reads one container by its filter; one that joins, stacks, groups or pages is refused before anything is built.
            var claim = QueryClaims.OneContainer(command, container.Name, "PostgreSQL", logger);
            if (claim.IsFailure || claim.IsCancelled)
                return Task.FromResult(claim.PassUp<NpgsqlCommand>());

            if (command.Unions is { Count: > 0 })
            {
                return Task.FromResult(container is IDataContainer stacked
                    ? UnionStatement(command, stacked, dbPath.Dialect, logger)
                    : Failure.From(PostgreSqlDataResultCodes.ByName("MissingPrimaryContainer"), logger));
            }

            if (command.Joins is { Count: > 0 })
            {
                return Task.FromResult(BuildJoinedSelectStatement(container, dbPath, command, returnedFieldNames, logger));
            }

            return Task.FromResult(
                BuildSelectStatement(container, dbPath, command.Filter, command.Projection, command.Ordering, command.Paging, command.ClaimsRows, returnedFieldNames, logger));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<NpgsqlCommand>>(
                Failure.From(PostgreSqlDataResultCodes.ByName("QueryTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// Builds a complete PostgreSQL SELECT statement, or refuses a paged read that has no order to page by.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    [ReturnsResultCodes(21020)]
    private static Result<NpgsqlCommand> BuildSelectStatement(
        IStorageContainer container,
        IDatabasePath dbPath,
        IFilterExpression? filter,
        IProjectionExpression? projection,
        IOrderingExpression? ordering,
        IPagingExpression? paging,
        bool claimsRows,
        IReadOnlyList<string> returnedFieldNames,
        ILogger<PostgreSqlQueryTranslator> logger)
    {
        var dialect = dbPath.Dialect;
        var sql = new StringBuilder();

        sql.Append(BuildSelectClause(container, projection, returnedFieldNames, null, dialect));

        // FROM clause
        sql.Append(CultureInfo.InvariantCulture, $" FROM {BuildQualifiedTableName(dbPath)}");

        // Get NpgsqlCommand
        var command = CreateCommand(sql.ToString());

        // WHERE clause
        if (filter?.Root != null)
        {
            var related = container is IDataContainer queried ? new SqlRelatedTables(queried, dbPath) : null;
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddParameter(command, n, v), related: related);
            command.CommandText += $" WHERE {whereClause}";
        }

        // ORDER BY clause
        if (ordering?.OrderedFields?.Count > 0)
        {
            var orderByClause = BuildOrderByClause(ordering, dialect);
            command.CommandText += $" ORDER BY {orderByClause}";
        }
        else if (paging != null)
        {
            // PostgreSQL LIMIT/OFFSET does not require ORDER BY, but a page of rows in no stated order is not a page. The order is
            // the one the container declares for its rows, its primary key; a container that declares none is refused (FDW-3454).
            var declaredOrder = container.DeclaredOrderFieldNames();
            if (declaredOrder.Count == 0)
            {
                return Failure.From(PostgreSqlTranslatorLog<PostgreSqlQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));
            }

            command.CommandText += $" ORDER BY {string.Join(", ", declaredOrder.Select(name => dialect.QuoteIdentifier(name)))}";
        }

        // LIMIT/OFFSET clause (paging) - PostgreSQL native syntax
        if (paging != null)
        {
            command.CommandText += $" {dialect.BuildPagingClause(paging)}";
        }

        // A claim (FDW-9487) locks each row it reads until the transaction ends: a second claim of the same row waits for the first unit to
        // end, then reads what it committed.
        if (claimsRows)
            command.CommandText += " FOR UPDATE";

        return Result<NpgsqlCommand>.Succeeded(command);
    }

    // The table a join's target is written as: with the schema of the path the join states (FDW-8945), or, when it states none, in the primary's own path, as it was.
    private static (IGenericMessage? Refusal, string Table) JoinTargetTable(IStorageContainer container, IJoinExpression join, IDatabasePath dbPath, ISqlDialect dialect, ILogger<PostgreSqlQueryTranslator> logger)
    {
        var (refusal, statedPath) = StatedJoinTarget(container, join, logger);
        if (refusal is not null)
            return (refusal, string.Empty);

        if (statedPath is not null)
            return (null, SqlNames.QualifiedTable(statedPath));

        return (null, string.IsNullOrEmpty(dbPath.Schema)
            ? dialect.QuoteIdentifier(join.TargetContainerName)
            : $"{dialect.QuoteIdentifier(dbPath.Schema)}.{dialect.QuoteIdentifier(join.TargetContainerName)}");
    }

    /// <summary>
    /// Builds a JOIN read: columns projected with per-field source qualifiers, FROM the primary
    /// container, joined to each target container on the supplied column pairs. Used by compound
    /// (pushed-down JOIN) datasets where all sources live in a single PostgreSQL store.
    /// Never emits <c>SELECT *</c>.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // JOIN iteration + condition validation + WHERE.
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<NpgsqlCommand> BuildJoinedSelectStatement(
        IStorageContainer container,
        IDatabasePath dbPath,
        IQueryCommand query,
        IReadOnlyList<string> returnedFieldNames,
        ILogger<PostgreSqlQueryTranslator> logger)
    {
        var joins = query.Joins;
        var filter = query.Filter;
        var primaryTable = dbPath.ObjectName;

        // Every identifier a join names is checked before any of it is written into the statement (SQL injection prevention): one that
        // is not a plain name is a coded refusal of the query, never a throw (FDW-4991).
        if (InvalidJoinIdentifier(joins) is { } invalid)
            return Failure.From(PostgreSqlTranslatorLog<PostgreSqlQueryTranslator>.JoinIdentifierInvalid(logger, container.Name, invalid));

        // Each join is stated by its join type's own SQL keyword, never by the text it carries; one the statement cannot state is a coded
        // refusal of the query (FDW-5099).
        if (JoinRefusal(joins, container.Name, logger) is { } joinRefusal)
            return Failure.From(joinRefusal);

        var dialect = dbPath.Dialect;
        if (GatheredRefusal(joins, dialect, container.Name, logger) is { } gatheredRefusal)
            return Failure.From(gatheredRefusal);

        var related = container is IDataContainer queried ? new SqlRelatedTables(queried, dbPath) : null;
        var gatheredParameters = new List<(string Name, object? Value)>();
        var sql = new StringBuilder();
        sql.Append(BuildSelectClause(container, query.Projection, returnedFieldNames, primaryTable, dialect));
        sql.Append(GatheredColumns(joins, dialect));
        sql.Append(CultureInfo.InvariantCulture, $" FROM {BuildQualifiedTableName(dbPath)}");

        for (var ordinal = 0; ordinal < joins.Count; ordinal++)
        {
            var join = joins[ordinal];
            if (join.Gathered is { } gathered)
            {
                if (related is null)
                    return Failure.From(PostgreSqlDataResultCodes.ByName("MissingPrimaryContainer"), logger);

                sql.Append(GatheredJoinClause(join, gathered, related, dialect, (n, v) => gatheredParameters.Add((n, v)), ordinal));
                continue;
            }

            var (targetRefusal, targetQuoted) = JoinTargetTable(container, join, dbPath, dialect, logger);
            if (targetRefusal is not null)
                return Failure.From(targetRefusal);

            // The left column is qualified with the container the join continues from, as on MsSql and Sqlite (FDW-5099).
            sql.Append(JoinClause(join, targetQuoted, primaryTable, dialect));
        }

        var command = CreateCommand(sql.ToString());
        foreach (var (name, value) in gatheredParameters)
            AddParameter(command, name, value);

        if (filter?.Root != null)
        {
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddParameter(command, n, v), primaryTable, related: related);
            command.CommandText += $" WHERE {whereClause}";
        }

        // The command's ordering and paging follow the WHERE, qualified the same way; a paged join that states no order is refused (FDW-4991).
        var (refused, orderAndPaging) = BuildJoinedOrderAndPaging(query.Ordering, query.Paging, dialect, primaryTable);
        if (refused)
            return Failure.From(PostgreSqlTranslatorLog<PostgreSqlQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));

        command.CommandText += orderAndPaging;
        return Result<NpgsqlCommand>.Succeeded(command);
    }

    /// <summary>
    /// Builds the SELECT clause — multi-source qualified projection, explicit PropertyNames, or
    /// schema fields. Never emits <c>SELECT *</c>.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Why: multi-source branch + PropertyNames + schema fields + container field names = branches over default 15.
    private static string BuildSelectClause(
        IStorageContainer container,
        IProjectionExpression? projection,
        IReadOnlyList<string> returnedFieldNames,
        string? tableQualifier,
        ISqlDialect dialect)
    {
        string Col(string name) => tableQualifier is null
            ? dialect.QuoteIdentifier(name)
            : $"{dialect.QuoteIdentifier(tableQualifier)}.{dialect.QuoteIdentifier(name)}";

        // Multi-source projection: each field carries its own SourceContainer qualifier.
        if (projection?.Fields.Any(f => f.SourceContainer != null) == true)
        {
            var cols = new List<string>(projection.Fields.Count);
            foreach (var field in projection.Fields)
            {
                if (!IsValidColumnName(field.PropertyName))
                    throw new ArgumentException(
                        $"Invalid projection field name '{field.PropertyName}'. Only alphanumeric characters and underscores allowed.",
                        nameof(projection));

                string col;
                if (field.SourceContainer != null)
                {
                    if (!IsValidColumnName(field.SourceContainer))
                        throw new ArgumentException(
                            $"Invalid projection source container '{field.SourceContainer}'. Only alphanumeric characters and underscores allowed.",
                            nameof(projection));
                    col = $"{dialect.QuoteIdentifier(field.SourceContainer)}.{dialect.QuoteIdentifier(field.PropertyName)}";
                }
                else
                {
                    col = Col(field.PropertyName);
                }

                if (field.Alias != null)
                {
                    if (!IsValidColumnName(field.Alias))
                        throw new ArgumentException(
                            $"Invalid projection alias '{field.Alias}'. Only alphanumeric characters and underscores allowed.",
                            nameof(projection));
                    col = $"{col} AS {dialect.QuoteIdentifier(field.Alias)}";
                }

                cols.Add(col);
            }
            return $"SELECT {string.Join(", ", cols)}";
        }

        // Explicit projection — caller's intent wins.
        if (projection?.PropertyNames?.Count > 0)
        {
            foreach (var propName in projection.PropertyNames)
            {
                if (!IsValidColumnName(propName))
                    throw new ArgumentException(
                        $"Invalid projection field name '{propName}'. Only alphanumeric characters and underscores allowed.",
                        nameof(projection));
            }
            return $"SELECT {string.Join(", ", projection.PropertyNames.Select(Col))}";
        }

        // The fields the command returns, decided by each field's datum type (FDW-988).
        if (returnedFieldNames.Count > 0)
            return $"SELECT {string.Join(", ", returnedFieldNames.Select(Col))}";

        throw new InvalidOperationException(
            $"Cannot build SELECT for container '{container.Name}': no columns available.");
    }

    // A query that stacks containers' rows: one UNION ALL statement, written by the shared builder (FDW-6946).
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<NpgsqlCommand> UnionStatement(IQueryCommand query, IDataContainer container, ISqlDialect dialect, ILogger<PostgreSqlQueryTranslator> logger)
    {
        var command = CreateCommand(string.Empty);
        var (refusal, sql) = BuildUnionStatement(query, container, dialect, (n, v) => AddParameter(command, n, v), logger);
        if (refusal is not null)
            return Failure.From(refusal);

        command.CommandText = sql;
        return Result<NpgsqlCommand>.Succeeded(command);
    }
}
