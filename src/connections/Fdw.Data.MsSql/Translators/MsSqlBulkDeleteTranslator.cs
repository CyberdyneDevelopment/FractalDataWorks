using System.Collections.Generic;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Commands.Data.Deletes;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Logging;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Translators;

/// <summary>
/// Translates <c>BulkDeleteCommand</c> to one set-based T-SQL batch (FDW-4954): stage the keys into a temporary table typed like
/// the target's key columns, then one <c>DELETE t FROM target t JOIN stage s ON keys</c>; with a soft delete, one
/// <c>UPDATE t SET flag ... FROM target t JOIN stage s ON keys</c> over the rows its mode selects and that are not flagged yet.
/// </summary>
/// <remarks>The rows affected are the target rows deleted (or flagged).</remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "BulkDelete", RestrictToCurrentCompilation = true)]
public sealed class MsSqlBulkDeleteTranslator : MsSqlDataCommandTranslatorBase, IMsSqlStagingTranslator
{
    /// <summary>Initializes a new instance of the <see cref="MsSqlBulkDeleteTranslator"/> class.</summary>
    public MsSqlBulkDeleteTranslator()
        : base("BulkDelete")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: a DELETE joined to the staged rows.</remarks>
    public override IReadOnlyList<string> Operations => ["Delete"];

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (container is null)
            return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkDeleteTranslator>.ContainerNull(logger.ForOwner<MsSqlBulkDeleteTranslator>(), nameof(MsSqlBulkDeleteTranslator))));

        try
        {
            return Task.FromResult(Inline(Batch(command, container, logger.ForOwner<MsSqlBulkDeleteTranslator>())));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlBulkDeleteTranslatorLog<MsSqlBulkDeleteTranslator>.TranslationFailed(logger.ForOwner<MsSqlBulkDeleteTranslator>(), ex, container.Name, ex.Message)));
        }
    }

    /// <inheritdoc/>
    /// <remarks>The same write as the inline translation, with the keys bulk copied into the temporary table instead of sent as JSON (FDW-4958).</remarks>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)
    {
        try
        {
            var batch = Batch(command, container, logger.ForOwner<MsSqlBulkDeleteTranslator>());
            return !batch.HasSucceeded(out var batchValue) ? batch.PassUp<MsSqlStagedWrite>() : batchValue!.AsStaged(container, logger);
        }
        catch (Exception ex)
        {
            return Failure.From(MsSqlBulkDeleteTranslatorLog<MsSqlBulkDeleteTranslator>.TranslationFailed(logger.ForOwner<MsSqlBulkDeleteTranslator>(), ex, container.Name, ex.Message));
        }
    }

    // A row that cannot be staged answers its own coded message, MSSQL-21040 or 21041 (FDW-6952).
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21040, 21041)]
    [ReturnsCodesOfArgument(nameof(batch))]
    private static Result<SqlCommand> Inline(Result<MsSqlSetBasedBatch> batch)
        => !batch.HasSucceeded(out var batchValue) ? batch.PassUp<SqlCommand>() : batchValue!.Inline();

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<MsSqlSetBasedBatch> Batch(IDataCommand command, IStorageContainer container, ILogger<MsSqlBulkDeleteTranslator> logger)
    {
        if (container.Path is not IDatabasePath path)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkDeleteTranslator>.InvalidContainerPath(logger, nameof(MsSqlBulkDeleteTranslator), container.Name));

        if (command is not IBulkDeleteCommand bulk)
            return Failure.From(MsSqlTranslatorLog<MsSqlBulkDeleteTranslator>.InvalidCommandType(logger, nameof(MsSqlBulkDeleteTranslator), nameof(IBulkDeleteCommand), command.GetType().Name));

        var data = GetCommandData(command);
        if (data is null)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkDeleteTranslator>.MissingInputData(logger, nameof(MsSqlBulkDeleteTranslator), container.Name));
        if (data is not IEnumerable rows)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkDeleteTranslator>.InvalidDataType(logger, nameof(MsSqlBulkDeleteTranslator), container.Name, data.GetType().Name));

        var problem = SetBasedColumns.Problem(bulk.Options, container, logger);
        if (problem is not null)
            return Failure.From(problem);

        // SetBasedColumns.Problem has refused a column the container does not declare; a declared name SQL Server cannot quote is refused here (FDW-6952).
        var unsafeName = MsSqlLoadColumns.FirstUnsafe(bulk.Options.KeyColumns);
        if (unsafeName is not null)
            return Failure.From(BulkDeleteOptionsLog<MsSqlBulkDeleteTranslator>.ColumnNameUnsafe(logger, unsafeName));

        if (command is ISoftDeletableCommand { SoftDelete.HasAbsentSet: true })
            return Failure.From(BulkDeleteOptionsLog<MsSqlBulkDeleteTranslator>.AbsentSetRefused(logger));

        var soft = MsSqlSoftDeleteSql.For(command, container, path.Dialect, allowAbsentSet: false, logger);
        if (soft.Problem is { } softProblem)
            return Failure.From(softProblem);

        var sample = SetBasedUnmatchedKeys.SampleOf(command, logger);
        return !sample.HasSucceeded(out var sampleValue) ? sample.PassUp<MsSqlSetBasedBatch>() : Statement(bulk.Options, rows, container, path, soft, sampleValue, logger);
    }

    [ReturnsResultCodes(21030, 91010)]
    private static Result<MsSqlSetBasedBatch> Statement(
        BulkDeleteOptions options, IEnumerable rows, IStorageContainer container, IDatabasePath path, MsSqlSoftDeleteFragments soft, int? sample,
        ILogger<MsSqlBulkDeleteTranslator> logger)
    {
        var keys = SetBasedColumns.Declared(container, options.KeyColumns);
        var batch = SetBasedRows.LastPerKey(rows, keys, out _);
        MsSqlBulkDeleteTranslatorLog<MsSqlBulkDeleteTranslator>.Translating(logger, container.Name, batch.Count);

        // A value a date key cannot take is refused here, with its own code, not left for SQL Server converting the staged rows (FDW-4726).
        var refused = MsSqlDateValues.Refusal(container, keys, batch, logger);
        if (!refused.IsSuccess)
            return refused.PassUp<MsSqlSetBasedBatch>();

        var dialect = path.Dialect;
        var target = BuildQualifiedTableName(path);
        var temp = MsSqlRowStaging.NewTempTableName();
        var join = $"FROM {target} AS t INNER JOIN {temp} AS s ON {string.Join(" AND ", keys.Select(key => $"t.{dialect.QuoteIdentifier(key)} = s.{dialect.QuoteIdentifier(key)}"))}";
        var statement = soft.Applies
            ? $"UPDATE t SET {string.Join(", ", soft.SetClauses("t", onlyWhenMarked: false))} {join} WHERE {string.Join(" AND ", new[] { soft.MarkerPredicate("t"), soft.NotYetFlagged("t") }.OfType<string>())}; "
            : $"DELETE t {join}; ";

        var command = CreateCommand(string.Empty);
        command.Parameters.AddRange(soft.Parameters.ToArray());
        MsSqlBulkDeleteTranslatorLog<MsSqlBulkDeleteTranslator>.Translated(logger, soft.Applies ? "soft delete" : "delete", container.Name, batch.Count, keys.Count);
        return Result<MsSqlSetBasedBatch>.Succeeded(new MsSqlSetBasedBatch(
            command, temp, target, dialect, keys, keys, batch, string.Empty, MsSqlUnmatchedKeys.Around(statement, sample, target, temp, keys, dialect, command),
            // Why a transaction when the command reports (FDW-4988): the count is read before the delete under UPDLOCK, HOLDLOCK, which holds only inside one.
            UseTransaction: sample is not null,
            IdentityInsert: keys.Any(key => MsSqlLoadColumns.IsIdentity(container, key))));
    }
}
