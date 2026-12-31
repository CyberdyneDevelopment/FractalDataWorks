using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite.Logging;
using Fdw.Data.Sqlite.Results;
using Fdw.Data.Sqlite.Translators;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Connections.Sql;

namespace Fdw.Services.Connections.Sqlite;

/// <summary>
/// Translates QueryCommand to a SQLite SELECT statement.
/// </summary>
[TypeOption(typeof(SqliteDataCommandTranslators), "Query", RestrictToCurrentCompilation = true)]
public sealed class SqliteQueryTranslator : SqliteDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteQueryTranslator"/> class.
    /// </summary>
    public SqliteQueryTranslator()
        : base("Query")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<SqliteCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IQueryCommand queryCommand)
            return Translate(queryCommand, container, logger.ForOwner<SqliteQueryTranslator>(), cancellationToken);

        return Task.FromResult<Result<SqliteCommand>>(
            Failure.From(SqliteDataResultCodes.ByName("InvalidCommandType"), logger));
    }

    /// <summary>
    /// Translates an <see cref="IQueryCommand"/> to a SQLite SELECT statement.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static — overload resolution pattern requires instance method")]
    [ConventionOverride(MaxCyclomaticComplexity = 25)]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<SqliteCommand>> Translate(
        IQueryCommand command,
        IStorageContainer container,
        ILogger<SqliteQueryTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("ContainerNull"), logger));

            // A claim (FDW-9487) needs a query that holds the rows it reads until its unit ends, which this kind does not have: refused, never read plainly.
            var claim = QueryClaims.Refused(command, container.Name, "SQLite", logger);
            if (claim.IsFailure || claim.IsCancelled)
                return Task.FromResult(claim.PassUp<SqliteCommand>());

            if (container.Path is not IDatabasePath dbPath)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger));

            if (container is not IDataContainer dataContainer)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("ContainerNotDataContainer"), logger));

            // The fields this command returns: each field's datum type decides, given what the command
            // includes (FDW-988). Null when the container declares no fields.
            List<string>? returnedFieldNames = container.Schema.Fields.Count == 0
                ? null
                : container.Schema
                    .GetReturnedFields(command.ReturnedDatumTypes, command.LeftOutDatumTypes)
                    .Select(f => f.Name)
                    .ToList();

            // Why no fall-back to every declared column: a container whose fields are all withheld has
            // nothing to return, and selecting everything would hand back what the datum types withhold.
            if (command.Projection?.PropertyNames?.Count is not > 0
                && (returnedFieldNames is null || returnedFieldNames.Count == 0))
            {
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("NoFieldsToProject"), logger));
            }

            var dialect = dbPath.Dialect;

            if (command.Unions is { Count: > 0 })
                return Task.FromResult(UnionStatement(command, dataContainer, dialect, logger));

            if (command.Joins is { Count: > 0 })
            {
                return Task.FromResult(BuildJoinedSelectStatement(dataContainer, dbPath, dialect, command, returnedFieldNames, logger));
            }

            return Task.FromResult(
                BuildSelectStatement(dataContainer, dbPath, dialect, command.Filter, command.Projection, command.Ordering, command.Paging, returnedFieldNames, logger));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog<SqliteDataCommandTranslatorBase>.TranslationFailed(TranslatorLogger, ex, "Query", ex.Message);
            return Task.FromResult<Result<SqliteCommand>>(
                Failure.From(SqliteDataResultCodes.ByName("QueryTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    // A paged read orders its rows by the primary key the container declares; a container that declares none is refused (FDW-3454).
    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    [ReturnsResultCodes(21020)]
    private static Result<SqliteCommand> BuildSelectStatement(
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        IFilterExpression? filter,
        IProjectionExpression? projection,
        IOrderingExpression? ordering,
        IPagingExpression? paging,
        List<string>? returnedFieldNames,
        ILogger<SqliteQueryTranslator> logger)
    {
        var selectClause = BuildSelectClause(container, projection, returnedFieldNames, null, dialect);
        var fromClause = $"FROM {BuildQualifiedTableName(dbPath)}";

        var sql = new StringBuilder();
        sql.Append(selectClause);
        sql.Append(' ');
        sql.Append(fromClause);

        var command = CreateCommand(sql.ToString());

        if (filter?.Root != null)
        {
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddParameter(command, n, v), related: new SqlRelatedTables(container, dbPath));
            command.CommandText += $" WHERE {whereClause}";
        }

        if (ordering?.OrderedFields?.Count > 0)
        {
            command.CommandText += $" ORDER BY {BuildOrderByClause(ordering, dialect)}";
        }
        else if (paging != null)
        {
            var declaredOrder = container.DeclaredOrderFieldNames();
            if (declaredOrder.Count == 0)
            {
                return Failure.From(SqliteConnectionLog<SqliteQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));
            }

            command.CommandText += $" ORDER BY {string.Join(", ", declaredOrder.Select(name => dialect.QuoteIdentifier(name)))}";
        }

        if (paging != null)
            command.CommandText += $" {dialect.BuildPagingClause(paging)}";

        return Result<SqliteCommand>.Succeeded(command);
    }

    // The table a join's target is written as: with the name of the path the join states (FDW-8945), or, when it states none, the container's bare name, as it was.
    private static (IGenericMessage? Refusal, string Table) JoinTargetTable(IDataContainer container, IJoinExpression join, ISqlDialect dialect, ILogger<SqliteQueryTranslator> logger)
    {
        var (refusal, statedPath) = StatedJoinTarget(container, join, logger);
        if (refusal is not null)
            return (refusal, string.Empty);

        return (null, statedPath is not null ? SqlNames.QualifiedTable(statedPath) : dialect.QuoteIdentifier(join.TargetContainerName));
    }

    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<SqliteCommand> BuildJoinedSelectStatement(
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        IQueryCommand query,
        List<string>? returnedFieldNames,
        ILogger<SqliteQueryTranslator> logger)
    {
        var joins = query.Joins;
        var filter = query.Filter;
        var primaryTable = dbPath.ObjectName;

        // Every identifier a join names is checked before any of it is written into the statement (SQL injection prevention): one that
        // is not a plain name is a coded refusal of the query, never a throw (FDW-4991).
        if (InvalidJoinIdentifier(joins) is { } invalid)
            return Failure.From(SqliteConnectionLog<SqliteQueryTranslator>.JoinIdentifierInvalid(logger, container.Name, invalid));

        // Each join is stated by its join type's own SQL keyword, never by the text it carries; one the statement cannot state is a coded
        // refusal of the query (FDW-5099).
        if (JoinRefusal(joins, container.Name, logger) is { } joinRefusal)
            return Failure.From(joinRefusal);

        if (GatheredRefusal(joins, dialect, container.Name, logger) is { } gatheredRefusal)
            return Failure.From(gatheredRefusal);

        var related = new SqlRelatedTables(container, dbPath);
        var gatheredParameters = new List<(string Name, object? Value)>();
        var sql = new StringBuilder();
        sql.Append(BuildSelectClause(container, query.Projection, returnedFieldNames, primaryTable, dialect));
        sql.Append(GatheredColumns(joins, dialect));
        sql.Append(" FROM ");
        sql.Append(BuildQualifiedTableName(dbPath));

        for (var ordinal = 0; ordinal < joins.Count; ordinal++)
        {
            var join = joins[ordinal];
            if (join.Gathered is { } gathered)
            {
                sql.Append(GatheredJoinClause(join, gathered, related, dialect, (n, v) => gatheredParameters.Add((n, v)), ordinal));
                continue;
            }

            var (targetRefusal, targetQuoted) = JoinTargetTable(container, join, dialect, logger);
            if (targetRefusal is not null)
                return Failure.From(targetRefusal);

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
            return Failure.From(SqliteConnectionLog<SqliteQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));

        command.CommandText += orderAndPaging;
        return Result<SqliteCommand>.Succeeded(command);
    }

    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Why: multi-source branch + PropertyNames + schema + container fallback = branches over default 15.
    private static string BuildSelectClause(
        IStorageContainer container,
        IProjectionExpression? projection,
        List<string>? returnedFieldNames,
        string? tableQualifier,
        ISqlDialect dialect)
    {
        string Col(string name) => tableQualifier is null
            ? dialect.QuoteIdentifier(name)
            : $"{dialect.QuoteIdentifier(tableQualifier)}.{dialect.QuoteIdentifier(name)}";

        // Multi-source projection: each field carries its own SourceContainer qualifier.
        // SQLite is schemaless — qualifiers are bare table names (no schema prefix).
        if (projection?.Fields.Any(f => f.SourceContainer != null) == true)
        {
            var cols = new List<string>(projection.Fields.Count);
            foreach (var field in projection.Fields)
            {
                if (!IsValidColumnName(field.PropertyName))
                    throw new ArgumentException($"Invalid projection field name '{field.PropertyName}'.", nameof(projection));

                string col;
                if (field.SourceContainer != null)
                {
                    if (!IsValidColumnName(field.SourceContainer))
                        throw new ArgumentException($"Invalid projection source container '{field.SourceContainer}'.", nameof(projection));
                    col = $"{dialect.QuoteIdentifier(field.SourceContainer)}.{dialect.QuoteIdentifier(field.PropertyName)}";
                }
                else
                {
                    col = Col(field.PropertyName);
                }

                if (field.Alias != null)
                {
                    if (!IsValidColumnName(field.Alias))
                        throw new ArgumentException($"Invalid projection alias '{field.Alias}'.", nameof(projection));
                    col = $"{col} AS {dialect.QuoteIdentifier(field.Alias)}";
                }

                cols.Add(col);
            }
            return $"SELECT {string.Join(", ", cols)}";
        }

        if (projection?.PropertyNames?.Count > 0)
        {
            foreach (var propName in projection.PropertyNames)
            {
                if (!IsValidColumnName(propName))
                    throw new ArgumentException($"Invalid projection field name '{propName}'.", nameof(projection));
            }
            return $"SELECT {string.Join(", ", projection.PropertyNames.Select(Col))}";
        }

        if (returnedFieldNames is { Count: > 0 })
            return $"SELECT {string.Join(", ", returnedFieldNames.Select(Col))}";

        throw new InvalidOperationException($"Cannot build SELECT for container '{container.Name}': no columns available.");
    }

    // A query that stacks containers' rows: one UNION ALL statement, written by the shared builder (FDW-6946).
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<SqliteCommand> UnionStatement(IQueryCommand query, IDataContainer container, ISqlDialect dialect, ILogger<SqliteQueryTranslator> logger)
    {
        var command = CreateCommand(string.Empty);
        var (refusal, sql) = BuildUnionStatement(query, container, dialect, (n, v) => AddParameter(command, n, v), logger);
        if (refusal is not null)
            return Failure.From(refusal);

        command.CommandText = sql;
        return Result<SqliteCommand>.Succeeded(command);
    }
}
