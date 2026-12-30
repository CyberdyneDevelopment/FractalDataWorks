using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Updates;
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
/// Translates <c>BulkUpdateCommand</c> to set-based SQLite statements (FDW-4953): the rows are a <c>VALUES</c> set and
/// <c>WITH s(cols) AS (VALUES ...) UPDATE target AS t SET ... FROM s WHERE keys</c> updates every matched row at once. A batch
/// with more values than one statement may bind is split into as few statements as the parameter limit allows, all in one command inside a savepoint
/// (<see cref="SqliteDataCommandTranslatorBase.ValueSets"/>, <see cref="SqliteDataCommandTranslatorBase.InSavepoint"/>).
/// </summary>
/// <remarks>
/// A key two rows share is collapsed to the last of them (<see cref="SetBasedRows.LastPerKey"/>). A soft delete is refused, as the
/// single-row update refuses it on this kind. The rows affected are the target rows updated.
/// </remarks>
[TypeOption(typeof(SqliteDataCommandTranslators), "BulkUpdate", RestrictToCurrentCompilation = true)]
public sealed class SqliteBulkUpdateTranslator : SqliteDataCommandTranslatorBase
{
    /// <summary>Initializes a new instance of the <see cref="SqliteBulkUpdateTranslator"/> class.</summary>
    public SqliteBulkUpdateTranslator()
        : base("BulkUpdate")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20101, 21004, 21012, 62027, 91010)]
    [ReturnsResultCodeRange(21000, 21001)]
    [ReturnsResultCodeRange(21008, 21009)]
    [ReturnsResultCodeRange(22070, 22075)]
    public override Task<Result<SqliteCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Task.FromResult(TranslateCommand(command, container, logger.ForOwner<SqliteBulkUpdateTranslator>()));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog<SqliteDataCommandTranslatorBase>.TranslationFailed(TranslatorLogger, ex, "BulkUpdate", ex.Message);
            return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("UpdateTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    [ReturnsResultCodes(20101, 21004, 62027, 91010)]
    [ReturnsResultCodeRange(21000, 21001)]
    [ReturnsResultCodeRange(21008, 21009)]
    [ReturnsResultCodeRange(22070, 22075)]
    private static Result<SqliteCommand> TranslateCommand(IDataCommand command, IStorageContainer? container, ILogger<SqliteBulkUpdateTranslator> logger)
    {
        if (container is null)
            return Failure.From(SqliteDataResultCodes.ByName("ContainerNull"), logger);
        if (container.Path is not IDatabasePath path)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger);
        if (command is not IBulkUpdateCommand bulk)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidCommandType"), logger);

        var data = GetCommandData(command);
        if (data is null)
            return Failure.From(SqliteDataResultCodes.ByName("MissingInputData"), logger, ResultDetails.Create("CommandType", command.CommandType));
        if (data is not IEnumerable rows)
            return Failure.From(SqliteDataResultCodes.ByName("InvalidDataType"), logger, ResultDetails.Create("ActualType", data.GetType().Name));

        var resolved = SetBasedColumns.Resolved(bulk.Options, container, rows, UpdatableFields.Of, logger);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<SqliteCommand>();

        var problem = SetBasedColumns.Problem(resolvedValue!, container, logger);
        if (problem is not null)
            return Failure.From(problem);

        RefuseSoftDeleteOnUpdate(command, container);
        var sample = SetBasedUnmatchedKeys.SampleOf(command, logger);
        return !sample.HasSucceeded(out var sampleValue)
            ? sample.PassUp<SqliteCommand>()
            : Result<SqliteCommand>.Succeeded(Statements(resolvedValue!, rows, container, path, sampleValue));
    }

    private static SqliteCommand Statements(BulkUpdateOptions options, IEnumerable rows, IStorageContainer container, IDatabasePath path, int? sample)
    {
        var dialect = path.Dialect;
        var keys = SetBasedColumns.Declared(container, options.KeyColumns);
        var sets = SetBasedColumns.Declared(container, options.SetColumns);
        var staged = SetBasedColumns.Declared(container, options.StagedColumns);
        var batch = SetBasedRows.LastPerKey(rows, keys, out _);

        var target = BuildQualifiedTableName(path);
        var assignments = string.Join(", ", sets.Select(column => $"{dialect.QuoteIdentifier(column)} = {SetBasedColumns.Assigned(options, $"s.{dialect.QuoteIdentifier(column)}", $"t.{dialect.QuoteIdentifier(column)}")}"));
        var on = string.Join(" AND ", keys.Select(key => $"t.{dialect.QuoteIdentifier(key)} = s.{dialect.QuoteIdentifier(key)}"));
        var command = CreateCommand(string.Empty);
        command.CommandText = sample is { } size
            ? ReportingUnmatched("fdw_bulk_update", command, batch, staged, keys, size, target, container, dialect, stage => $"UPDATE {target} AS t SET {assignments} FROM {stage} AS s WHERE {on};")
            : InSavepoint(
                "fdw_bulk_update",
                ValueSets(command, batch, staged, container, dialect).Select(values => $"{values}UPDATE {target} AS t SET {assignments} FROM s WHERE {on};"));
        return command;
    }
}
