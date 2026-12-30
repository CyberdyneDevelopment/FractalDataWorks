using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Deletes;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite.Logging;
using Fdw.Data.Sqlite.Results;
using Fdw.Data.Sqlite.Translators;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sqlite;

/// <summary>
/// Translates <c>BulkDeleteCommand</c> to set-based SQLite statements (FDW-4954): the keys are a <c>VALUES</c> set and
/// <c>WITH s(keys) AS (VALUES ...) DELETE FROM target AS t WHERE EXISTS (SELECT 1 FROM s WHERE keys)</c> removes every matched
/// row at once; a soft delete flags them with the shared soft-delete UPDATE over the same set. A batch with more keys than one
/// statement may bind is split only at the parameter limit, all in one command inside a savepoint
/// (<see cref="SqliteDataCommandTranslatorBase.ValueSets"/>, <see cref="SqliteDataCommandTranslatorBase.InSavepoint"/>).
/// </summary>
/// <remarks>The rows affected are the target rows deleted (or flagged).</remarks>
[TypeOption(typeof(SqliteDataCommandTranslators), "BulkDelete", RestrictToCurrentCompilation = true)]
public sealed class SqliteBulkDeleteTranslator : SqliteDataCommandTranslatorBase
{
    /// <summary>Initializes a new instance of the <see cref="SqliteBulkDeleteTranslator"/> class.</summary>
    public SqliteBulkDeleteTranslator()
        : base("BulkDelete")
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
        try
        {
            return Task.FromResult(TranslateCommand(command, container, logger.ForOwner<SqliteBulkDeleteTranslator>()));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog<SqliteDataCommandTranslatorBase>.TranslationFailed(TranslatorLogger, ex, "BulkDelete", ex.Message);
            return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("DeleteTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<SqliteCommand> TranslateCommand(IDataCommand command, IStorageContainer? container, ILogger<SqliteBulkDeleteTranslator> logger)
    {
        if (container is null)
            return Failure.From(SqliteDataResultCodes.ByName("ContainerNull"), logger);
        if (container.Path is not IDatabasePath path)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger);
        if (command is not IBulkDeleteCommand bulk)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidCommandType"), logger);

        var data = GetCommandData(command);
        if (data is null)
            return Failure.From(SqliteDataResultCodes.ByName("MissingInputData"), logger, ResultDetails.Create("CommandType", command.CommandType));
        if (data is not IEnumerable rows)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidDataType"), logger, ResultDetails.Create("ActualType", data.GetType().Name));

        var problem = SetBasedColumns.Problem(bulk.Options, container, logger);
        if (problem is not null)
            return Failure.From(problem);

        // Soft-delete options this target cannot take answer their own coded message, never an exception's text (FDW-6952).
        if ((command as ISoftDeletableCommand)?.SoftDelete is { } soft && SoftDeleteProblem(soft, container, path.Dialect, logger) is { } softProblem)
            return Failure.From(softProblem);

        var sample = SetBasedUnmatchedKeys.SampleOf(command, logger);
        return !sample.HasSucceeded(out var sampleValue)
            ? sample.PassUp<SqliteCommand>()
            : Result<SqliteCommand>.Succeeded(Statements(bulk.Options, rows, container, path, (command as ISoftDeletableCommand)?.SoftDelete, sampleValue, logger));
    }

    private static SqliteCommand Statements(BulkDeleteOptions options, IEnumerable rows, IStorageContainer container, IDatabasePath path, SoftDeleteOptions? soft, int? sample, ILogger<SqliteBulkDeleteTranslator> logger)
    {
        var dialect = path.Dialect;
        var keys = SetBasedColumns.Declared(container, options.KeyColumns);
        var batch = SetBasedRows.LastPerKey(rows, keys, out _);
        var target = BuildQualifiedTableName(path);
        var keyMatch = string.Join(" AND ", keys.Select(key => $"t.{dialect.QuoteIdentifier(key)} = s.{dialect.QuoteIdentifier(key)}"));
        var matched = $"EXISTS (SELECT 1 FROM s WHERE {keyMatch})";

        var command = CreateCommand(string.Empty);
        if (sample is { } size)
        {
            command.CommandText = ReportingUnmatched("fdw_bulk_delete", command, batch, keys, keys, size, target, container, dialect, stage =>
            {
                var staged = $"EXISTS (SELECT 1 FROM {stage} AS s WHERE {keyMatch})";
                return soft is null
                    ? $"DELETE FROM {target} AS t WHERE {staged};"
                    : $"{BuildSoftDeleteUpdate($"{target} AS t", dialect, soft, container, "CURRENT_TIMESTAMP", staged, (name, value) => AddOnce(command, name, value), logger)};";
            });
            return command;
        }

        var sets = ValueSets(command, batch, keys, container, dialect);
        command.CommandText = InSavepoint("fdw_bulk_delete", sets.Select(values => soft is null
            ? $"{values}DELETE FROM {target} AS t WHERE {matched};"
            : $"{values}{BuildSoftDeleteUpdate($"{target} AS t", dialect, soft, container, "CURRENT_TIMESTAMP", matched, (name, value) => AddOnce(command, name, value), logger)};"));
        return command;
    }

    // The soft delete's own parameters are the same for every group of keys, so each is added once.
    private static void AddOnce(SqliteCommand command, string name, object? value)
    {
        if (!command.Parameters.Contains($"@{name}"))
            AddParameter(command, name, value);
    }
}
