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
using Fdw.Data.Sqlite.Logging;
using Fdw.Data.Sqlite.Results;
using Fdw.Data.Sqlite.Translators;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sqlite;

/// <summary>
/// Translates FindCommand to a SQLite SELECT with LIKE-based cross-field search.
/// </summary>
[TypeOption(typeof(SqliteDataCommandTranslators), "Find", RestrictToCurrentCompilation = true)]
public sealed class SqliteFindTranslator : SqliteDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteFindTranslator"/> class.
    /// </summary>
    public SqliteFindTranslator()
        : base("Find")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21009, 21014)]
    [ReturnsResultCodeRange(21000, 21001)]
    public override Task<Result<SqliteCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is FindCommand<object> ||
            (command.GetType().IsGenericType &&
             command.GetType().GetGenericTypeDefinition() == typeof(FindCommand<>)))
        {
            return TranslateFind(command, container, logger, cancellationToken);
        }

        return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("InvalidCommandType"), logger));
    }

    [ReturnsResultCodes(21014)]
    [ReturnsResultCodeRange(21000, 21001)]
    private static Task<Result<SqliteCommand>> TranslateFind(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            if (container == null)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("ContainerNull"), logger));

            if (container.Path is not IDatabasePath dbPath)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger));

            var commandType = command.GetType();
            var searchTerm = (string)(commandType.GetProperty("SearchTerm")!.GetValue(command) ?? string.Empty);
            var fieldNames = commandType.GetProperty("FieldNames")!.GetValue(command) as IReadOnlyList<string>;
            var caseSensitive = (bool)commandType.GetProperty("CaseSensitive")!.GetValue(command)!;
            var maxResults = commandType.GetProperty("MaxResults")!.GetValue(command) as int?;

            if (string.IsNullOrWhiteSpace(searchTerm))
                return Task.FromResult<Result<SqliteCommand>>(
                    Failure.From(SqliteDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", "SearchTerm cannot be empty")));

            return Task.FromResult(Result<SqliteCommand>.Succeeded(BuildFindStatement(container, dbPath, searchTerm, fieldNames, caseSensitive, maxResults)));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog<SqliteDataCommandTranslatorBase>.TranslationFailed(TranslatorLogger, ex, "Find", ex.Message);
            return Task.FromResult<Result<SqliteCommand>>(
                Failure.From(SqliteDataResultCodes.ByName("FindTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static SqliteCommand BuildFindStatement(
        IStorageContainer container,
        IDatabasePath dbPath,
        string searchTerm,
        IReadOnlyList<string>? fieldNames,
        bool caseSensitive,
        int? maxResults)
    {
        var dialect = dbPath.Dialect;
        var sql = new StringBuilder("SELECT");

        var searchColumns = fieldNames != null && fieldNames.Count > 0
            ? (IReadOnlyList<string>)fieldNames
            : container.Schema.Fields
                .Where(f => f.FieldType.ClrType == typeof(string))
                .Select(f => f.Name)
                .ToList();

        foreach (var column in searchColumns)
        {
            if (!IsValidColumnName(column))
                throw new ArgumentException($"Invalid column name '{column}'.", nameof(fieldNames));
        }

        // SQLite: GLOB for case-sensitive, LIKE for case-insensitive
        string Matches(string column) => caseSensitive
            ? $"{dialect.QuoteIdentifier(column)} GLOB {dialect.ParameterPrefix}searchTerm"
            : $"{dialect.QuoteIdentifier(column)} LIKE {dialect.ParameterPrefix}searchTerm";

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

        sql.Append(CultureInfo.InvariantCulture, $" FROM {BuildQualifiedTableName(dbPath)}");

        if (searchColumns.Count == 0)
        {
            sql.Append(CultureInfo.InvariantCulture, $" WHERE {dialect.AlwaysFalsePredicate}");
            return CreateCommand(sql.ToString());
        }

        var command = CreateCommand(sql.ToString());

        var likeConditions = new List<string>();
        foreach (var column in searchColumns)
        {
            likeConditions.Add(Matches(column));
        }

        command.CommandText += $" WHERE {string.Join(" OR ", likeConditions)}";

        var searchValue = caseSensitive
            ? $"*{EscapeGlobWildcards(searchTerm)}*"
            : $"%{EscapeLikeWildcards(searchTerm)}%";

        AddParameter(command, "searchTerm", searchValue);

        if (maxResults.HasValue)
            command.CommandText += $" LIMIT {maxResults.Value}";

        return command;
    }

    private static string EscapeLikeWildcards(string value)
        => value.Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private static string EscapeGlobWildcards(string value)
        => value.Replace("[", "[[]", StringComparison.Ordinal).Replace("*", "[*]", StringComparison.Ordinal).Replace("?", "[?]", StringComparison.Ordinal);
}
