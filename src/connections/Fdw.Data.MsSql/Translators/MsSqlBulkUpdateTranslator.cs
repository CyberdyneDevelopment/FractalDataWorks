using System.Collections.Generic;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Commands.Data.Updates;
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
/// Translates <c>BulkUpdateCommand</c> to one set-based T-SQL batch (FDW-4953): stage the rows into a temporary table typed
/// like the target, then one <c>UPDATE t SET ... FROM target t JOIN stage s ON keys</c>. The Modify* audit columns are
/// restamped as the single-row update does, and a marker soft delete flags the rows its marker selects in the same statement.
/// </summary>
/// <remarks>
/// A key two rows share is collapsed to the last of them (<see cref="SetBasedRows.LastPerKey"/>): a join of two source rows
/// to one target row would apply either. The rows affected are the target rows updated.
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "BulkUpdate", RestrictToCurrentCompilation = true)]
public sealed class MsSqlBulkUpdateTranslator : MsSqlDataCommandTranslatorBase, IMsSqlStagingTranslator
{
    /// <summary>Initializes a new instance of the <see cref="MsSqlBulkUpdateTranslator"/> class.</summary>
    public MsSqlBulkUpdateTranslator()
        : base("BulkUpdate")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: an UPDATE joined to the staged rows.</remarks>
    public override IReadOnlyList<string> Operations => ["Update"];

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
            return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkUpdateTranslator>.ContainerNull(logger.ForOwner<MsSqlBulkUpdateTranslator>(), nameof(MsSqlBulkUpdateTranslator))));

        try
        {
            return Task.FromResult(Inline(Batch(command, container, logger.ForOwner<MsSqlBulkUpdateTranslator>())));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlBulkUpdateTranslatorLog<MsSqlBulkUpdateTranslator>.TranslationFailed(logger.ForOwner<MsSqlBulkUpdateTranslator>(), ex, container.Name, ex.Message)));
        }
    }

    /// <inheritdoc/>
    /// <remarks>The same write as the inline translation, with the rows bulk copied into the temporary table instead of sent as JSON (FDW-4958).</remarks>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)
    {
        try
        {
            var batch = Batch(command, container, logger.ForOwner<MsSqlBulkUpdateTranslator>());
            return !batch.HasSucceeded(out var batchValue) ? batch.PassUp<MsSqlStagedWrite>() : batchValue!.AsStaged(container, logger);
        }
        catch (Exception ex)
        {
            return Failure.From(MsSqlBulkUpdateTranslatorLog<MsSqlBulkUpdateTranslator>.TranslationFailed(logger.ForOwner<MsSqlBulkUpdateTranslator>(), ex, container.Name, ex.Message));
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
    private static Result<MsSqlSetBasedBatch> Batch(IDataCommand command, IStorageContainer container, ILogger<MsSqlBulkUpdateTranslator> logger)
    {
        if (container.Path is not IDatabasePath path)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkUpdateTranslator>.InvalidContainerPath(logger, nameof(MsSqlBulkUpdateTranslator), container.Name));

        if (command is not IBulkUpdateCommand bulk)
            return Failure.From(MsSqlTranslatorLog<MsSqlBulkUpdateTranslator>.InvalidCommandType(logger, nameof(MsSqlBulkUpdateTranslator), nameof(IBulkUpdateCommand), command.GetType().Name));

        var data = GetCommandData(command);
        if (data is null)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkUpdateTranslator>.MissingInputData(logger, nameof(MsSqlBulkUpdateTranslator), container.Name));
        if (data is not IEnumerable rows)
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlBulkUpdateTranslator>.InvalidDataType(logger, nameof(MsSqlBulkUpdateTranslator), container.Name, data.GetType().Name));

        var resolved = SetBasedColumns.Resolved(bulk.Options, container, rows, UpdatableFields.Of, logger);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<MsSqlSetBasedBatch>();

        var problem = SetBasedColumns.Problem(resolvedValue!, container, logger);
        if (problem is not null)
            return Failure.From(problem);

        // SetBasedColumns.Problem has refused a column the container does not declare; a declared name SQL Server cannot quote is refused here (FDW-6952).
        var unsafeName = MsSqlLoadColumns.FirstUnsafe(resolvedValue!.StagedColumns);
        if (unsafeName is not null)
            return Failure.From(BulkUpdateOptionsLog<MsSqlBulkUpdateTranslator>.ColumnNameUnsafe(logger, unsafeName));

        var soft = MsSqlSoftDeleteSql.For(command, container, path.Dialect, allowAbsentSet: false, logger);
        if (soft.Problem is { } softProblem)
            return Failure.From(softProblem);

        var sample = SetBasedUnmatchedKeys.SampleOf(command, logger);
        return !sample.HasSucceeded(out var sampleValue) ? sample.PassUp<MsSqlSetBasedBatch>() : Statement(resolvedValue!, rows, container, path, soft, sampleValue, logger);
    }

    [ReturnsResultCodes(21030, 91010)]
    private static Result<MsSqlSetBasedBatch> Statement(
        BulkUpdateOptions options, IEnumerable rows, IStorageContainer container, IDatabasePath path, MsSqlSoftDeleteFragments soft, int? sample,
        ILogger<MsSqlBulkUpdateTranslator> logger)
    {
        var keys = SetBasedColumns.Declared(container, options.KeyColumns);
        var sets = SetBasedColumns.Declared(container, options.SetColumns).Where(column => !MsSqlModifyAuditColumns.Is(column)).ToList();
        var staged = SetBasedColumns.Declared(container, options.StagedColumns);

        var batch = SetBasedRows.LastPerKey(rows, keys, out var collapsed);
        MsSqlBulkUpdateTranslatorLog<MsSqlBulkUpdateTranslator>.Translating(logger, container.Name, batch.Count);

        // A value a date column cannot take is refused here, with its own code, not left for SQL Server converting the staged rows (FDW-4726).
        var refused = MsSqlDateValues.Refusal(container, staged, batch, logger);
        if (!refused.IsSuccess)
            return refused.PassUp<MsSqlSetBasedBatch>();

        var dialect = path.Dialect;
        var target = BuildQualifiedTableName(path);
        var temp = MsSqlRowStaging.NewTempTableName();
        var assignments = sets.Select(column => $"t.{dialect.QuoteIdentifier(column)} = {SetBasedColumns.Assigned(options, $"s.{dialect.QuoteIdentifier(column)}", $"t.{dialect.QuoteIdentifier(column)}")}")
            .Concat(MsSqlModifyAuditColumns.Declared(container).Select(audit => $"t.{dialect.QuoteIdentifier(audit.Column)} = {audit.Expression}"))
            .Concat(soft.SetClauses("t", onlyWhenMarked: true));
        var on = string.Join(" AND ", keys.Select(key => $"t.{dialect.QuoteIdentifier(key)} = s.{dialect.QuoteIdentifier(key)}"));

        var command = CreateCommand(string.Empty);
        command.Parameters.AddRange(soft.Parameters.ToArray());
        MsSqlBulkUpdateTranslatorLog<MsSqlBulkUpdateTranslator>.Translated(logger, container.Name, batch.Count, keys.Count, sets.Count, collapsed);
        return Result<MsSqlSetBasedBatch>.Succeeded(new MsSqlSetBasedBatch(
            command, temp, target, dialect, staged, keys, batch,
            string.Empty,
            MsSqlUnmatchedKeys.Around($"UPDATE t SET {string.Join(", ", assignments)} FROM {target} AS t INNER JOIN {temp} AS s ON {on}; ", sample, target, temp, keys, dialect, command),
            UseTransaction: true,
            IdentityInsert: staged.Any(column => MsSqlLoadColumns.IsIdentity(container, column))));
    }
}
