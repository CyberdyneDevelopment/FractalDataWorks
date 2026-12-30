using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.Data.MsSql.Translators;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Connections.Sql;

namespace Fdw.Data.MsSql;

/// <summary>
/// Translates QueryCommand to T-SQL SELECT statement.
/// </summary>
/// <remarks>
/// <para>
/// Builds T-SQL SELECT statements with:
/// <list type="bullet">
/// <item>SELECT clause - field projection or explicit schema fields</item>
/// <item>FROM clause - from container's physical name</item>
/// <item>WHERE clause - from Filter expression (uses FilterOperator.SqlOperator)</item>
/// <item>ORDER BY clause - from Ordering expression</item>
/// <item>OFFSET/FETCH clause - from Paging expression (SQL Server 2012+)</item>
/// </list>
/// </para>
/// <para>
/// Uses FilterOperator properties to avoid switch statements - each operator knows its SQL representation.
/// </para>
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "Query", RestrictToCurrentCompilation = true)]
public sealed class MsSqlQueryTranslator : MsSqlDataCommandTranslatorBase
{
    /// <summary>The table hint a claim (FDW-9487) is read under: an update lock on each row read, row locks only, and an index seek.</summary>
    internal const string ClaimHint = " WITH (UPDLOCK, ROWLOCK, FORCESEEK)";

    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlQueryTranslator"/> class.
    /// </summary>
    public MsSqlQueryTranslator()
        : base("Query")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: a SELECT.</remarks>
    public override IReadOnlyList<string> Operations => ["Query"];

    /// <summary>
    /// Base Translate - dispatches to typed overload or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        // Runtime dispatch to typed overload
        if (command is IQueryCommand queryCommand)
        {
            return Translate(queryCommand, container, logger.ForOwner<MsSqlQueryTranslator>(), cancellationToken);
        }

        return Task.FromResult<Result<SqlCommand>>(
            Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.InvalidCommandType(
                    logger.ForOwner<MsSqlQueryTranslator>(),
                    "MsSqlQueryTranslator",
                    "IQueryCommand",
                    command.GetType().Name)));
    }

    /// <summary>
    /// Translates an IQueryCommand to a T-SQL SELECT statement.
    /// Overload resolution ensures this method is called for IQueryCommand instances.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static - overload resolution pattern requires instance method")]
    [ConventionOverride(MaxCyclomaticComplexity = 25)]  // Why: container/path validation + four metadata reads + projection-empty guard pushes branches over the default 15.
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<SqlCommand>> Translate(
        IQueryCommand command,
        IStorageContainer container,
        ILogger<MsSqlQueryTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.QueryContainerNull(logger)));
            }

            // Validate container path is a database path
            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.QueryPathNotDatabase(
                            logger, container.Name, container.Path.GetType().Name)));
            }

            if (container is not IDataContainer dataContainer)
                return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.ContainerNotDataContainer(logger, container.Name)));

            // A filter value a date column cannot be compared with is refused here, with its own code, not sent to SQL Server as a parameter (FDW-4726).
            var refused = MsSqlDateValues.Refusal(container.Name, container.Schema.Fields, command.Filter, logger);
            if (!refused.IsSuccess)
                return Task.FromResult(refused.PassUp<SqlCommand>());

            var returnedFieldNames = ReturnedFieldNames(command, container);

            // Why no fall-back to every declared column: a container whose fields are all withheld
            // (Metadata, Descriptive, DbKey the command did not include) has nothing to return, and
            // selecting everything instead would hand back exactly what the datum types withhold.
            if (command.Projection?.PropertyNames?.Count is not > 0
                && (returnedFieldNames is null || returnedFieldNames.Count == 0))
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.NoFieldsToProject(
                            logger,
                            container.Name)));
            }

            var dialect = dbPath.Dialect;

            MsSqlTranslatorLog<MsSqlQueryTranslator>.TranslatingQuery(
                logger,
                container.Name,
                command.Aggregation is not null ? "aggregate" : command.Joins is { Count: > 0 } ? "joined" : "single-table",
                command.Joins.Count);

            return Task.FromResult(BuildStatement(command, dataContainer, dbPath, dialect, returnedFieldNames, logger));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(
                Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.QueryTranslationThrew(
                        logger, ex, container.Name, ex.Message)));
        }
    }

    /// <summary>
    /// The SELECT for the query's shape: an aggregate over one container, a joined read, or a
    /// single-table read.
    /// </summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<SqlCommand> BuildStatement(
        IQueryCommand command,
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        List<string>? returnedFieldNames,
        ILogger<MsSqlQueryTranslator> logger)
    {
        // A claim (FDW-9487) reads one container by its filter; one that joins, stacks, groups or pages is refused before anything is built.
        var claim = QueryClaims.OneContainer(command, container.Name, "SQL Server", logger);
        if (claim.IsFailure || claim.IsCancelled)
            return claim.PassUp<SqlCommand>();

        if (command.Unions is { Count: > 0 })
            return UnionStatement(command, container, dialect, logger);

        SqlCommand sqlCommand;
        if (command.Aggregation is not null)
        {
            if (command.Joins is { Count: > 0 })
            {
                return Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.AggregationWithJoins(
                        logger, container.Name, command.Joins.Count));
            }

            sqlCommand = BuildAggregateSelectStatement(
                container, dbPath, dialect, command.Aggregation, command.Filter, command.Ordering, command.Paging);
        }
        else if (command.Joins is { Count: > 0 })
        {
            return BuildJoinedSelectStatement(
                container, dbPath, dialect, command, returnedFieldNames,
                logger);
        }
        else
        {
            // No JOIN → the single-table path (bare column names), which refuses a paged read with no order.
            return BuildSelectStatement(
                container,
                dbPath,
                dialect,
                command.Filter,
                command.Projection,
                command.Ordering,
                command.Paging,
                command.ClaimsRows,
                returnedFieldNames,
                logger);
        }

        return Result<SqlCommand>.Succeeded(sqlCommand);
    }

    /// <summary>
    /// The names of the container's fields this command returns, or null when the container declares
    /// no fields. Each field's datum type decides, given what the command states (FDW-988).
    /// </summary>
    private static List<string>? ReturnedFieldNames(IQueryCommand command, IStorageContainer container)
    {
        if (container.Schema.Fields.Count == 0)
            return null;

        return container.Schema
            .GetReturnedFields(command.ReturnedDatumTypes, command.LeftOutDatumTypes)
            .Select(f => f.Name)
            .ToList();
    }

    /// <summary>
    /// Builds a complete T-SQL SELECT statement, or refuses a paged read that has no order to page by.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // SQL SELECT builder with conditional clauses (projection, WHERE, ORDER BY, paging)
    [ReturnsResultCodes(21020)]
    private static Result<SqlCommand> BuildSelectStatement(
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        IFilterExpression? filter,
        IProjectionExpression? projection,
        IOrderingExpression? ordering,
        IPagingExpression? paging,
        bool claimsRows,
        List<string>? returnedFieldNames,
        ILogger<MsSqlQueryTranslator> logger)
    {
        var selectClause = BuildSelectClause(container, projection, returnedFieldNames, null, dialect);

        // A claim (FDW-9487) takes an update lock on each row it reads, held until the transaction ends, and finds the rows by an index seek:
        // a second claim of the same row waits for the first unit to end, then reads what it committed. With no index to seek on, the server
        // refuses the read (Msg 8622, answered 500 MSSQL-61007) and never scans. The seek is on the claim's key and never on a flag column's index (FDW-10108).
        var fromClause = claimsRows
            ? $"FROM {BuildQualifiedTableName(dbPath)}{ClaimHint}"
            : $"FROM {BuildQualifiedTableName(dbPath)}";

        var sql = new StringBuilder();
        sql.Append(selectClause);
        sql.Append(' ');
        sql.Append(fromClause);

        // Get SqlCommand
        var command = CreateCommand(sql.ToString());

        // WHERE clause
        if (filter?.Root != null)
        {
            var whereClause = claimsRows ? MsSqlForcedSeek.Where(filter, Conditions, []) : Conditions(filter);
            command.CommandText += $" WHERE {whereClause}";
        }

        // ORDER BY clause (required for OFFSET/FETCH)
        if (ordering?.OrderedFields?.Count > 0)
        {
            command.CommandText += $" ORDER BY {BuildOrderByClause(ordering, dialect)}";
        }
        else if (paging != null)
        {
            // OFFSET/FETCH requires an ORDER BY. The order a page follows is the one the container declares for its rows, its
            // primary key; a container that declares none is refused, because a page of rows in a guessed order is not a page (FDW-3454).
            var declaredOrder = container.DeclaredOrderFieldNames();
            if (declaredOrder.Count == 0)
            {
                return Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));
            }

            command.CommandText += $" ORDER BY {string.Join(", ", declaredOrder.Select(name => dialect.QuoteIdentifier(name)))}";
        }

        // OFFSET/FETCH clause (paging)
        if (paging != null)
        {
            command.CommandText += $" {dialect.BuildPagingClause(paging)}";
        }

        return Result<SqlCommand>.Succeeded(command);

        string Conditions(IFilterExpression conditions) =>
            BuildWhereClause(conditions, dialect, (n, v) => AddFilterParameter(command, n, v), related: new SqlRelatedTables(container, dbPath));
    }

    /// <summary>The database path of a JOIN target, found among the containers of the primary container's data store, in the path the join states when it states one.</summary>
    /// <remarks>
    /// A container name is unique within its path, not within the store (FDW-8880): a join that states a path (FDW-8945) reads the container of that path, and one that
    /// holds none there is refused with the paths that hold the name; a join that states the name only is refused, listing the paths, when none or more than one holds it,
    /// and is not answered with one of them.
    /// </remarks>
    [ReturnsResultCodes(22042)]
    [ReturnsResultCodeRange(21030, 21031)]
    private static Result<IDatabasePath> JoinTargetPath(IDataContainer primary, IJoinExpression join, ILogger<MsSqlQueryTranslator> logger)
    {
        var targetContainerName = join.TargetContainerName;
        var matches = StoreContainers.Held(primary, targetContainerName, join.TargetPathName);
        if (matches.Count == 0 && join.TargetPathName is { } stated)
        {
            return Failure.From(QueryCommandLog<MsSqlQueryTranslator>.JoinTargetNotInPath(
                logger, primary.Name, targetContainerName, stated, StoreContainers.PathsHolding(primary, targetContainerName)));
        }

        if (matches.Count != 1)
        {
            return Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.JoinTargetNotDeclaredOnce(
                logger, primary.Name, targetContainerName, primary.Parent.Store.Name, StoreContainers.Listed(primary, matches)));
        }

        return matches[0].Path is IDatabasePath path
            ? Result<IDatabasePath>.Succeeded(path)
            : Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.JoinTargetNotDatabasePath(
                logger, primary.Name, targetContainerName));
    }

    /// <summary>
    /// Builds a JOIN read: the primary (child) container's columns SELECTed and table-qualified,
    /// FROM the child, joined to each target container on the supplied column pairs, with a
    /// table-qualified WHERE. Used by the configuration typed-body read (child joined to its parent
    /// on the FK from metadata, filtered by the parent's durable Id). Never emits <c>SELECT *</c>;
    /// only the primary container's columns are projected (the joined parent is not projected), unless a
    /// multi-source projection names each column's container (a Compound data set). The command's ordering
    /// and paging follow the WHERE, qualified the same way; a paged join that states no order is refused
    /// (FDW-4991).
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // JOIN iteration + condition validation + WHERE + order/paging.
    [ReturnsResultCodes(22042, 91010)]
    [ReturnsResultCodeRange(21020, 21021)]
    [ReturnsResultCodeRange(21030, 21031)]
    [ReturnsResultCodeRange(22030, 22032)]
    [ReturnsResultCodeRange(22038, 22040)]
    private static Result<SqlCommand> BuildJoinedSelectStatement(
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        IQueryCommand query,
        List<string>? returnedFieldNames,
        ILogger<MsSqlQueryTranslator> logger)
    {
        var joins = query.Joins;
        var filter = query.Filter;
        var primaryTable = dbPath.ObjectName;

        // Every identifier a join names is checked before any of it is written into the statement (SQL injection prevention): one that
        // is not a plain name is a coded refusal of the query, never a throw (FDW-4991).
        if (InvalidJoinIdentifier(joins) is { } invalid)
            return Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.JoinIdentifierInvalid(logger, container.Name, invalid));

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

            // The join target is qualified with its own path's schema: a child and its owner can be
            // declared in different paths (transform.FieldMappingTransformation hangs from
            // data.DataSetFieldMapping), so the primary path's schema is not the target's.
            var targetResult = JoinTargetPath(container, join, logger);
            if (!targetResult.HasSucceeded(out var targetPathValue) || targetPathValue is not { } targetPath)
                return targetResult.PassUp<SqlCommand>();

            var targetQuoted = string.IsNullOrEmpty(targetPath.Database)
                ? $"{dialect.QuoteIdentifier(targetPath.Schema!)}.{dialect.QuoteIdentifier(join.TargetContainerName)}"
                : $"{dialect.QuoteIdentifier(targetPath.Database)}.{dialect.QuoteIdentifier(targetPath.Schema!)}.{dialect.QuoteIdentifier(join.TargetContainerName)}";

            sql.Append(JoinClause(join, targetQuoted, primaryTable, dialect));
        }

        var command = CreateCommand(sql.ToString());
        foreach (var (name, value) in gatheredParameters)
            AddFilterParameter(command, name, value);

        // WHERE — bare columns qualify to the primary (child) table; dotted "Parent.Col" qualify to
        // the parent table (how the caller filters on the parent's durable Id).
        if (filter?.Root != null)
        {
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddFilterParameter(command, n, v), primaryTable, related: related);
            command.CommandText += $" WHERE {whereClause}";
        }

        var (refused, orderAndPaging) = BuildJoinedOrderAndPaging(query.Ordering, query.Paging, dialect, primaryTable);
        if (refused)
            return Failure.From(MsSqlTranslatorLog<MsSqlQueryTranslator>.PagedQueryHasNoOrder(logger, container.Name));

        command.CommandText += orderAndPaging;
        return Result<SqlCommand>.Succeeded(command);
    }

    /// <summary>
    /// Builds the SELECT clause for a query — explicit projection, schema fields, or container
    /// field names. Never emits <c>SELECT *</c>. When <paramref name="tableQualifier"/> is set
    /// (a JOIN is present), each column is qualified with that table name.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Why: multi-source projection branch + single-source paths + schema/container fallback = branches over default 15.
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
        // This branch fires for compound (pushed-down JOIN) queries where columns from
        // different containers are projected with per-field qualifiers and logical aliases.
        // Single-source queries never set SourceContainer, so they never enter this branch.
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
                {
                    throw new ArgumentException(
                        $"Invalid projection field name '{propName}'. Only alphanumeric characters and underscores allowed.",
                        nameof(projection));
                }
            }

            return $"SELECT {string.Join(", ", projection.PropertyNames.Select(Col))}";
        }

        // The fields the command returns, decided by each field's datum type (FDW-988).
        if (returnedFieldNames is { Count: > 0 })
        {
            return $"SELECT {string.Join(", ", returnedFieldNames.Select(Col))}";
        }

        throw new InvalidOperationException(
            $"Cannot build SELECT for container '{container.Name}': no columns available.");
    }

    /// <summary>
    /// SQL-aggregate function keywords this translator will emit. The producer (a DataSet strategy
    /// building an <see cref="IAggregationExpression"/> from <c>ISimpleDataSetConfiguration.Aggregates</c>) is
    /// responsible for mapping domain function names to one of these; anything else fails loud here.
    /// </summary>
    private static readonly HashSet<string> AllowedAggregateFunctions =
        new(StringComparer.OrdinalIgnoreCase) { "SUM", "COUNT", "AVG", "MIN", "MAX" };

    /// <summary>
    /// Builds a query-time aggregate SELECT: the group-by columns plus each aggregate expression
    /// (<c>FUNC(col) AS alias</c>), a WHERE from the filter, and a GROUP BY over the group-by columns.
    /// Never emits <c>SELECT *</c>; every identifier is validated and quoted.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Why: group-by + aggregate projection loops + WHERE + optional ORDER BY.
    private static SqlCommand BuildAggregateSelectStatement(
        IDataContainer container,
        IDatabasePath dbPath,
        ISqlDialect dialect,
        IAggregationExpression aggregation,
        IFilterExpression? filter,
        IOrderingExpression? ordering,
        IPagingExpression? paging)
    {
        if (aggregation.GroupByFields.Count == 0 && aggregation.Aggregations.Count == 0)
        {
            throw new InvalidOperationException(
                $"Aggregation for container '{container.Name}' has neither group-by fields nor aggregate functions.");
        }

        var selectCols = new List<string>(aggregation.GroupByFields.Count + aggregation.Aggregations.Count);

        foreach (var groupField in aggregation.GroupByFields)
        {
            if (!IsValidColumnName(groupField))
            {
                throw new ArgumentException(
                    $"Invalid group-by field '{groupField}'. Only alphanumeric characters and underscores allowed.",
                    nameof(aggregation));
            }

            selectCols.Add(dialect.QuoteIdentifier(groupField));
        }

        foreach (var measure in aggregation.Aggregations)
        {
            if (!IsValidColumnName(measure.Key))
            {
                throw new ArgumentException(
                    $"Invalid aggregate output column '{measure.Key}'. Only alphanumeric characters and underscores allowed.",
                    nameof(aggregation));
            }

            selectCols.Add($"{BuildAggregateExpression(measure.Value, dialect)} AS {dialect.QuoteIdentifier(measure.Key)}");
        }

        // The window runs after GROUP BY and before OFFSET/FETCH, so it counts every group, not the page.
        if (aggregation.IncludeGroupCount && aggregation.GroupByFields.Count > 0)
            selectCols.Add($"COUNT(*) OVER () AS {dialect.QuoteIdentifier(AggregationExpression.GroupCountColumn)}");

        var sql = new StringBuilder();
        sql.Append("SELECT ");
        sql.Append(string.Join(", ", selectCols));
        sql.Append(" FROM ");
        sql.Append(BuildQualifiedTableName(dbPath));

        var command = CreateCommand(sql.ToString());

        // WHERE applies before grouping.
        if (filter?.Root != null)
        {
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddFilterParameter(command, n, v), related: new SqlRelatedTables(container, dbPath));
            command.CommandText += $" WHERE {whereClause}";
        }

        if (aggregation.GroupByFields.Count > 0)
        {
            command.CommandText += $" GROUP BY {string.Join(", ", aggregation.GroupByFields.Select(dialect.QuoteIdentifier))}";
        }

        AppendAggregateOrderAndPaging(command, dialect, aggregation, ordering, paging);

        return command;
    }

    /// <summary>
    /// Orders and pages a grouped read. An ordering may name a group-by column or an aggregate's output
    /// column; anything else is left out, as it always was. A page needs an order that never ties, so the
    /// group-by columns follow whatever the caller asked for.
    /// </summary>
    private static void AppendAggregateOrderAndPaging(
        SqlCommand command,
        ISqlDialect dialect,
        IAggregationExpression aggregation,
        IOrderingExpression? ordering,
        IPagingExpression? paging)
    {
        var orderable = aggregation.GroupByFields.Concat(aggregation.Aggregations.Keys).ToList();
        var callerOrder = ordering?.OrderedFields is { } fields
            && fields.Count > 0
            && fields.All(o => orderable.Contains(o.PropertyName, StringComparer.OrdinalIgnoreCase));
        var pages = paging is not null && aggregation.GroupByFields.Count > 0;
        if (!callerOrder && !pages)
            return;

        var clauses = new List<string>();
        if (callerOrder)
            clauses.Add(BuildOrderByClause(ordering!, dialect));

        if (pages)
        {
            var named = ordering?.OrderedFields.Select(o => o.PropertyName).ToList() ?? [];
            clauses.AddRange(aggregation.GroupByFields
                .Where(g => !callerOrder || !named.Contains(g, StringComparer.OrdinalIgnoreCase))
                .Select(dialect.QuoteIdentifier));
        }

        command.CommandText += $" ORDER BY {string.Join(", ", clauses)}";
        if (pages)
            command.CommandText += $" {dialect.BuildPagingClause(paging!)}";
    }

    /// <summary>
    /// Parses a producer-supplied aggregate spec of the form <c>FUNC(Field)</c> or <c>FUNC(*)</c> and
    /// re-emits it with the function validated against <see cref="AllowedAggregateFunctions"/> and the
    /// inner column quoted. Rejecting anything outside the grammar keeps the path injection-safe even
    /// though the spec value is a string.
    /// </summary>
    private static string BuildAggregateExpression(string spec, ISqlDialect dialect)
    {
        var open = spec.IndexOf('(', StringComparison.Ordinal);
        var close = spec.AsSpan().LastIndexOf(')');
        if (open <= 0 || close != spec.Length - 1 || close <= open)
        {
            throw new ArgumentException($"Invalid aggregate spec '{spec}'. Expected FUNC(Field) or FUNC(*).", nameof(spec));
        }

        var func = spec.Substring(0, open).Trim();
        if (!AllowedAggregateFunctions.Contains(func))
        {
            throw new ArgumentException(
                $"Unsupported aggregate function '{func}' in spec '{spec}'. Allowed: {string.Join(", ", AllowedAggregateFunctions)}.",
                nameof(spec));
        }

        var inner = spec.Substring(open + 1, close - open - 1).Trim();
        if (string.Equals(inner, "*", StringComparison.Ordinal))
        {
            return $"{func.ToUpperInvariant()}(*)";
        }

        if (!IsValidColumnName(inner))
        {
            throw new ArgumentException($"Invalid aggregate column '{inner}' in spec '{spec}'.", nameof(spec));
        }

        return $"{func.ToUpperInvariant()}({dialect.QuoteIdentifier(inner)})";
    }

    // A query that stacks containers' rows: one UNION ALL statement, written by the shared builder (FDW-6946).
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<SqlCommand> UnionStatement(IQueryCommand query, IDataContainer container, ISqlDialect dialect, ILogger<MsSqlQueryTranslator> logger)
    {
        var command = CreateCommand(string.Empty);
        var (refusal, sql) = BuildUnionStatement(query, container, dialect, (n, v) => AddFilterParameter(command, n, v), logger);
        if (refusal is not null)
            return Failure.From(refusal);

        command.CommandText = sql;
        return Result<SqlCommand>.Succeeded(command);
    }
}
