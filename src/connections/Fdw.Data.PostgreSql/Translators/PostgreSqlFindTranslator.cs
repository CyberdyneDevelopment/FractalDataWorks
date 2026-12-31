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
using Fdw.Data.PostgreSql.Logging;
using Fdw.Data.PostgreSql.Results;
using Fdw.Data.PostgreSql.Translators;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.PostgreSql;

/// <summary>
/// Translates FindCommand to PostgreSQL SELECT with LIKE/ILIKE-based cross-field search.
/// </summary>
/// <remarks>
/// <para>
/// Builds PostgreSQL SELECT statements with:
/// <list type="bullet">
/// <item>SELECT * FROM "schema"."table"</item>
/// <item>WHERE col1 ILIKE @searchTerm OR col2 ILIKE @searchTerm ... (case-insensitive by default)</item>
/// <item>WHERE col1 LIKE @searchTerm OR col2 LIKE @searchTerm ... (case-sensitive)</item>
/// <item>Optional LIMIT N for max results</item>
/// </list>
/// </para>
/// <para>
/// Uses PostgreSQL ILIKE for case-insensitive search instead of COLLATE.
/// </para>
/// </remarks>
[TypeOption(typeof(PostgreSqlDataCommandTranslators), "Find", RestrictToCurrentCompilation = true)]
public sealed class PostgreSqlFindTranslator : PostgreSqlDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlFindTranslator"/> class.
    /// </summary>
    public PostgreSqlFindTranslator()
        : base("Find")
    {
    }

    /// <summary>
    /// Base Translate - dispatches to find-specific logic or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodes(21000, 21005, 91000, 91007)]
    public override Task<Result<NpgsqlCommand>> Translate(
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

        return Task.FromResult<Result<NpgsqlCommand>>(
            Failure.From(PostgreSqlTranslatorLog<PostgreSqlFindTranslator>.InvalidCommandType(
                    logger.ForOwner<PostgreSqlFindTranslator>(),
                    "PostgreSqlFindTranslator",
                    "FindCommand<T>",
                    command.GetType().Name)));
    }

    [ReturnsResultCodes(21000, 21005, 91007)]
    private static Task<Result<NpgsqlCommand>> TranslateFind(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken)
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

            // Extract FindCommand properties via reflection (generic type erasure)
            var commandType = command.GetType();
            var searchTerm = (string)(commandType.GetProperty("SearchTerm")!.GetValue(command) ?? string.Empty);
            var fieldNames = commandType.GetProperty("FieldNames")!.GetValue(command) as IReadOnlyList<string>;
            var caseSensitive = (bool)commandType.GetProperty("CaseSensitive")!.GetValue(command)!;
            var maxResults = commandType.GetProperty("MaxResults")!.GetValue(command) as int?;

            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", "SearchTerm cannot be empty")));
            }

            var npgsqlCommand = BuildFindStatement(
                container,
                dbPath,
                searchTerm,
                fieldNames,
                caseSensitive,
                maxResults);

            return Task.FromResult(Result<NpgsqlCommand>.Succeeded(npgsqlCommand));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<NpgsqlCommand>>(
                Failure.From(PostgreSqlDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static NpgsqlCommand BuildFindStatement(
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

        // PostgreSQL: ILIKE for case-insensitive, LIKE for case-sensitive
        var likeOperator = caseSensitive ? "LIKE" : "ILIKE";
        string Matches(string column) => $"{dialect.QuoteIdentifier(column)} {likeOperator} {dialect.ParameterPrefix}searchTerm";

        sql.Append("SELECT");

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

        // Why a column per searched field: which fields held the term is measured by the same predicate that chose the row,
        // so the answer cannot disagree with the WHERE clause (FDW-1361).
        foreach (var column in searchColumns)
        {
            sql.Append(CultureInfo.InvariantCulture,
                $", CASE WHEN {Matches(column)} THEN 1 ELSE 0 END AS {dialect.QuoteIdentifier(FindMatchColumn.NameFor(column))}");
        }

        // FROM clause
        sql.Append(CultureInfo.InvariantCulture, $" FROM {BuildQualifiedTableName(dbPath)}");

        if (searchColumns.Count == 0)
        {
            sql.Append(CultureInfo.InvariantCulture, $" WHERE {dialect.AlwaysFalsePredicate}");
            return CreateCommand(sql.ToString());
        }

        // Build WHERE clause with LIKE/ILIKE conditions
        var command = CreateCommand(sql.ToString());

        var likeConditions = new List<string>();
        foreach (var column in searchColumns)
        {
            likeConditions.Add(Matches(column));
        }

        command.CommandText += $" WHERE {string.Join(" OR ", likeConditions)}";

        // Add the search term parameter with wildcards
        AddParameter(command, "searchTerm", $"%{EscapeLikeWildcards(searchTerm)}%");

        // LIMIT instead of TOP (PostgreSQL syntax)
        if (maxResults.HasValue)
        {
            command.CommandText += $" LIMIT {maxResults.Value}";
        }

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
        // PostgreSQL LIKE escape: backslash is the default escape character
        return value
            .Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
    }
}
