using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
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

namespace Fdw.Data.MsSql;

/// <summary>
/// Translates FindCommand to T-SQL SELECT with LIKE-based cross-field search.
/// </summary>
/// <remarks>
/// <para>
/// Builds T-SQL SELECT statements with:
/// <list type="bullet">
/// <item>SELECT * FROM [schema].[table]</item>
/// <item>WHERE col1 LIKE @p0 OR col2 LIKE @p0 ...</item>
/// <item>Optional COLLATE for case sensitivity control</item>
/// <item>Optional TOP N for max results</item>
/// </list>
/// </para>
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "Find", RestrictToCurrentCompilation = true)]
public sealed class MsSqlFindTranslator : MsSqlDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlFindTranslator"/> class.
    /// </summary>
    public MsSqlFindTranslator()
        : base("Find")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: a SELECT of the rows that match.</remarks>
    public override IReadOnlyList<string> Operations => ["Query"];

    /// <summary>
    /// Base Translate - dispatches to find-specific logic or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodes(91000, 91004)]
    [ReturnsResultCodeRange(20000, 20001)]
    public override Task<Result<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is FindCommand<object> ||
            command.GetType().IsGenericType &&
            command.GetType().GetGenericTypeDefinition() == typeof(FindCommand<>))
        {
            return TranslateFind(command, container, logger, cancellationToken);
        }

        return Task.FromResult<Result<SqlCommand>>(
            Failure.From(MsSqlTranslatorLog<MsSqlFindTranslator>.InvalidCommandType(
                    logger.ForOwner<MsSqlFindTranslator>(),
                    "MsSqlFindTranslator",
                    "FindCommand<T>",
                    command.GetType().Name)));
    }

    [ReturnsResultCodes(91004)]
    [ReturnsResultCodeRange(20000, 20001)]
    private static Task<Result<SqlCommand>> TranslateFind(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlDataResultCodes.ByName("ContainerNull"), logger));
            }

            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlDataResultCodes.ByName("InvalidContainerPath"), logger));
            }

            // Extract FindCommand properties via reflection (generic type erasure)
            var commandType = command.GetType();
            var searchTerm = (string)(commandType.GetProperty("SearchTerm")!.GetValue(command) ?? string.Empty);
            var fieldNames = commandType.GetProperty("FieldNames")!.GetValue(command) as IReadOnlyList<string>;
            var caseSensitive = (bool)commandType.GetProperty("CaseSensitive")!.GetValue(command)!;
            var maxResults = commandType.GetProperty("MaxResults")!.GetValue(command) as int?;

            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", "SearchTerm cannot be empty")));
            }

            var sqlCommand = BuildFindStatement(
                container,
                dbPath,
                searchTerm,
                fieldNames,
                caseSensitive,
                maxResults);

            return Task.FromResult(Result<SqlCommand>.Succeeded(sqlCommand));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(
                Failure.From(MsSqlDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static SqlCommand BuildFindStatement(
        IStorageContainer container,
        IDatabasePath dbPath,
        string searchTerm,
        IReadOnlyList<string>? fieldNames,
        bool caseSensitive,
        int? maxResults)
    {
        var dialect = dbPath.Dialect;
        var sql = new StringBuilder();

        // Determine which columns to search
        var searchColumns = ResolveSearchColumns(container, fieldNames);
        foreach (var column in searchColumns)
        {
            if (!IsValidColumnName(column))
            {
                throw new ArgumentException(
                    $"Invalid column name '{column}'. Only alphanumeric characters and underscores allowed.",
                    nameof(fieldNames));
            }
        }

        var collateClause = caseSensitive
            ? " COLLATE Latin1_General_CS_AS"
            : string.Empty;

        // SELECT clause
        if (maxResults.HasValue)
        {
            sql.Append(CultureInfo.InvariantCulture, $"SELECT TOP ({maxResults.Value})");
        }
        else
        {
            sql.Append("SELECT");
        }

        // A search returns the detail columns: a search states no datum types, so each field's datum type
        // decides (FDW-988).
        var returnedFields = container.Schema.GetReturnedFields(returned: [], leftOut: []);
        if (returnedFields.Count > 0)
        {
            var fields = string.Join(", ", returnedFields.Select(f => dialect.QuoteIdentifier(f.Name)));
            sql.Append(CultureInfo.InvariantCulture, $" {fields}");
        }
        else
        {
            sql.Append(" *");
        }

        // Why a column per searched field: which fields held the term is measured by the same predicate, and the same
        // collation, that chose the row, so the answer cannot disagree with the WHERE clause (FDW-1361).
        foreach (var column in searchColumns)
        {
            sql.Append(CultureInfo.InvariantCulture,
                $", CASE WHEN {dialect.QuoteIdentifier(column)}{collateClause} LIKE {dialect.ParameterPrefix}searchTerm THEN 1 ELSE 0 END AS {dialect.QuoteIdentifier(FindMatchColumn.NameFor(column))}");
        }

        // FROM clause
        sql.Append(CultureInfo.InvariantCulture, $" FROM {BuildQualifiedTableName(dbPath)}");

        if (searchColumns.Count == 0)
        {
            // No searchable columns - return query that returns no rows
            sql.Append(CultureInfo.InvariantCulture, $" WHERE {dialect.AlwaysFalsePredicate}");
            return CreateCommand(sql.ToString());
        }

        // Build WHERE clause with LIKE conditions
        var command = CreateCommand(sql.ToString());

        var likeConditions = new List<string>();
        foreach (var column in searchColumns)
        {
            likeConditions.Add($"{dialect.QuoteIdentifier(column)}{collateClause} LIKE {dialect.ParameterPrefix}searchTerm");
        }

        command.CommandText += $" WHERE {string.Join(" OR ", likeConditions)}";

        // Add the search term parameter with wildcards
        AddParameter(command, "searchTerm", $"%{EscapeLikeWildcards(searchTerm)}%");

        return command;
    }

    private static IReadOnlyList<string> ResolveSearchColumns(
        IStorageContainer container,
        IReadOnlyList<string>? fieldNames)
    {
        if (fieldNames != null && fieldNames.Count > 0)
        {
            return fieldNames;
        }

        // Default: search all string-type columns
        var stringColumns = new List<string>();
        foreach (var field in container.Schema.Fields)
        {
            if (field.FieldType.ClrType == typeof(string))
            {
                stringColumns.Add(field.Name);
            }
        }

        return stringColumns;
    }

    private static string EscapeLikeWildcards(string value)
    {
        return value
            .Replace("[", "[[]", StringComparison.Ordinal)
            .Replace("%", "[%]", StringComparison.Ordinal)
            .Replace("_", "[_]", StringComparison.Ordinal);
    }
}
