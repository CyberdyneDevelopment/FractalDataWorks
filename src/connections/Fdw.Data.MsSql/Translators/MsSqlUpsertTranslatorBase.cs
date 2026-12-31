using System.Collections.Generic;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Upserts;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql.Translators;

/// <summary>
/// Shared translation of <see cref="IUpsertCommand"/> to one set-based T-SQL batch. The upsert and bulk upsert
/// translators differ only in the command name they answer to.
/// </summary>
public abstract class MsSqlUpsertTranslatorBase : MsSqlDataCommandTranslatorBase, IMsSqlStagingTranslator
{
    private readonly string _translatorName;

    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlUpsertTranslatorBase"/> class.
    /// </summary>
    /// <param name="name">The command name this translator answers to (must match its <c>[TypeOption]</c>).</param>
    protected MsSqlUpsertTranslatorBase(string name)
        : base(name)
    {
        _translatorName = $"MsSql{name}Translator";
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: a MERGE: an INSERT of the rows that are not there and an UPDATE of those that are.</remarks>
    public override IReadOnlyList<string> Operations => ["Insert", "Update"];

    /// <summary>
    /// Translates an upsert command into a single batch: stage the rows, update or close the changed rows, insert the
    /// missing keys. Returns a failure result with a reason when the command cannot be translated.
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
        var containerName = container is null ? "<null>" : container.Name;
        MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.Translating(logger.ForOwner<MsSqlUpsertTranslatorBase>(), _translatorName, containerName);

        try
        {
            return Task.FromResult(TranslateCommand(command, container, containerName, logger.ForOwner<MsSqlUpsertTranslatorBase>()));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(Failure.From(MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.TranslationFailed(logger.ForOwner<MsSqlUpsertTranslatorBase>(), ex, _translatorName, containerName, ex.Message)));
        }
    }

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<SqlCommand> TranslateCommand(IDataCommand command, IStorageContainer? container, string containerName, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        if (container is null)
        {
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.ContainerNull(logger, _translatorName));
        }

        if (container.Path is not IDatabasePath path)
        {
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.InvalidContainerPath(logger, _translatorName, containerName));
        }

        if (command is not IUpsertCommand upsert)
        {
            return Failure.From(MsSqlTranslatorLog<MsSqlUpsertTranslatorBase>.InvalidCommandType(logger, _translatorName, nameof(IUpsertCommand), command.GetType().Name));
        }

        var rows = GetCommandData(command);
        if (rows is null)
        {
            MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.MissingInputData(logger, _translatorName, containerName);
            return Failed("MissingInputData", "CommandType", _translatorName, logger);
        }

        return rows is IEnumerable collection
            ? Statement(upsert.Options, collection, container, path, containerName, logger)
            : InvalidRows(rows, containerName, logger);
    }

    [ReturnsResultCodes(21005)]
    private Result<SqlCommand> InvalidRows(object rows, string containerName, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var actual = rows.GetType().Name;
        MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.InvalidDataType(logger, _translatorName, containerName, actual);
        return Failed("InvalidDataType", "ActualType", actual, logger);
    }

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<SqlCommand> Statement(
        UpsertOptions options,
        IEnumerable rows,
        IStorageContainer container,
        IDatabasePath path,
        string containerName,
        ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var batch = Batch(options, rows, container, path, containerName, logger);
        if (!batch.HasSucceeded(out var batchValue))
            return batch.PassUp<SqlCommand>();

        // A row that cannot be staged answers its own coded message, MSSQL-21040 or 21041, not MSSQL-21006 with the reason as a detail (FDW-6952).
        var command = batchValue!.Inline();
        if (!command.HasSucceeded(out _))
            return command;

        MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.Translated(
            logger, _translatorName, containerName, options.KeyColumns.Count, options.Versioning is not null);
        return command;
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
            if (container.Path is not IDatabasePath path)
                return Failure.From(MsSqlDataResultCodes.ByName("InvalidContainerPath"), logger);
            if (command is not IUpsertCommand upsert)
                return Failure.From(MsSqlTranslatorLog<MsSqlUpsertTranslatorBase>.InvalidCommandType(logger.ForOwner<MsSqlUpsertTranslatorBase>(), _translatorName, nameof(IUpsertCommand), command.GetType().Name));
            if (GetCommandData(command) is not IEnumerable rows)
                return Failure.From(MsSqlDataResultCodes.ByName("MissingInputData"), logger, ResultDetails.Create("CommandType", _translatorName));

            var batch = Batch(upsert.Options, rows, container, path, container.Name, logger.ForOwner<MsSqlUpsertTranslatorBase>());
            return !batch.HasSucceeded(out var batchValue) ? batch.PassUp<MsSqlStagedWrite>() : batchValue!.AsStaged(container, logger);
        }
        catch (Exception ex)
        {
            return Failure.From(MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.TranslationFailed(logger.ForOwner<MsSqlUpsertTranslatorBase>(), ex, _translatorName, container.Name, ex.Message));
        }
    }

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<MsSqlSetBasedBatch> Batch(
        UpsertOptions options,
        IEnumerable rows,
        IStorageContainer container,
        IDatabasePath path,
        string containerName,
        ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var dialect = path.Dialect;
        var problem = MsSqlUpsertStatement.Problem(options, container, dialect, logger);
        if (problem is not null)
            return Failure.From(problem);

        // The rows are read once; a value a date column cannot take is refused here, with MSSQL-21030, not left for the database to fail converting the staged rows (FDW-4726).
        var all = rows.Cast<object>().ToList();
        var refused = MsSqlDateValues.Refusal(container, options.WriteColumns, all, logger);
        if (!refused.IsSuccess)
            return refused.PassUp<MsSqlSetBasedBatch>();

        var batch = new MsSqlUpsertStatement(options, container, dialect, BuildQualifiedTableName(path)).Batch(CreateCommand(string.Empty), all);
        return batch is null
            ? Refused(containerName, "a value source could not be rendered", logger).PassUp<MsSqlSetBasedBatch>()
            : Result<MsSqlSetBasedBatch>.Succeeded(batch);
    }

    [ReturnsResultCodes(21006)]
    private Result<SqlCommand> Refused(string containerName, string reason, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        MsSqlUpsertTranslatorLog<MsSqlUpsertTranslatorBase>.InvalidOptions(logger, _translatorName, containerName, reason);
        return Failed("InvalidUpsertOptions", "Reason", reason, logger);
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(code), Collection = typeof(MsSqlDataResultCodes))]
    private static Result<SqlCommand> Failed(string code, string detailName, string detail, ILogger logger) =>
        Failure.From(MsSqlDataResultCodes.ByName(code), logger, ResultDetails.Create(detailName, detail));
}
