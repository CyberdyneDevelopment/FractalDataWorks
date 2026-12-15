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
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
    public override Task<IGenericResult<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var containerName = container is null ? "<null>" : container.Name;
        MsSqlUpsertTranslatorLog.Translating(logger, _translatorName, containerName);

        try
        {
            return Task.FromResult(TranslateCommand(command, container, containerName, logger));
        }
        catch (Exception ex)
        {
            return Task.FromResult(GenericResult<SqlCommand>.Failure(MsSqlUpsertTranslatorLog.TranslationFailed(logger, ex, _translatorName, containerName, ex.Message)));
        }
    }

    private IGenericResult<SqlCommand> TranslateCommand(IDataCommand command, IStorageContainer? container, string containerName, ILogger logger)
    {
        if (container is null)
        {
            return GenericResult<SqlCommand>.Failure(MsSqlUpsertTranslatorLog.ContainerNull(logger, _translatorName));
        }

        if (container.Path is not IDatabasePath path)
        {
            return GenericResult<SqlCommand>.Failure(MsSqlUpsertTranslatorLog.InvalidContainerPath(logger, _translatorName, containerName));
        }

        if (command is not IUpsertCommand upsert)
        {
            return GenericResult<SqlCommand>.Failure(
                MsSqlTranslatorLog.InvalidCommandType(logger, _translatorName, nameof(IUpsertCommand), command.GetType().Name));
        }

        var rows = GetCommandData(command);
        if (rows is null)
        {
            MsSqlUpsertTranslatorLog.MissingInputData(logger, _translatorName, containerName);
            return Failed("MissingInputData", "CommandType", _translatorName, logger);
        }

        return rows is IEnumerable collection
            ? Statement(upsert.Options, collection, container, path, containerName, logger)
            : InvalidRows(rows, containerName, logger);
    }

    private IGenericResult<SqlCommand> InvalidRows(object rows, string containerName, ILogger logger)
    {
        var actual = rows.GetType().Name;
        MsSqlUpsertTranslatorLog.InvalidDataType(logger, _translatorName, containerName, actual);
        return Failed("InvalidDataType", "ActualType", actual, logger);
    }

    private IGenericResult<SqlCommand> Statement(
        UpsertOptions options,
        IEnumerable rows,
        IStorageContainer container,
        IDatabasePath path,
        string containerName,
        ILogger logger)
    {
        var batch = Batch(options, rows, container, path, containerName, logger);
        if (batch.IsFailure)
            return batch.ToNewResult<SqlCommand>();

        var command = batch.Value!.Inline(out var rowsProblem);
        if (command is null)
            return Refused(containerName, rowsProblem ?? string.Empty, logger);

        MsSqlUpsertTranslatorLog.Translated(
            logger, _translatorName, containerName, options.KeyColumns.Count, options.Versioning is not null);
        return GenericResult<SqlCommand>.Success(command);
    }

    /// <inheritdoc/>
    /// <remarks>The same write as the inline translation, with the rows bulk copied into the temporary table instead of sent as JSON (FDW-4958).</remarks>
    public IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)
    {
        try
        {
            if (container.Path is not IDatabasePath path)
                return GenericResult<MsSqlStagedWrite>.Failure(MsSqlDataResultCodes.ByName("InvalidContainerPath"), logger);
            if (command is not IUpsertCommand upsert)
                return GenericResult<MsSqlStagedWrite>.Failure(
                    MsSqlTranslatorLog.InvalidCommandType(logger, _translatorName, nameof(IUpsertCommand), command.GetType().Name));
            if (GetCommandData(command) is not IEnumerable rows)
                return GenericResult<MsSqlStagedWrite>.Failure(MsSqlDataResultCodes.ByName("MissingInputData"), logger, ResultDetails.Create("CommandType", _translatorName));

            var batch = Batch(upsert.Options, rows, container, path, container.Name, logger);
            return batch.IsFailure ? batch.ToNewResult<MsSqlStagedWrite>() : batch.Value!.AsStaged(container, logger);
        }
        catch (Exception ex)
        {
            return GenericResult<MsSqlStagedWrite>.Failure(MsSqlUpsertTranslatorLog.TranslationFailed(logger, ex, _translatorName, container.Name, ex.Message));
        }
    }

    private IGenericResult<MsSqlSetBasedBatch> Batch(
        UpsertOptions options,
        IEnumerable rows,
        IStorageContainer container,
        IDatabasePath path,
        string containerName,
        ILogger logger)
    {
        var dialect = path.Dialect;
        var problem = MsSqlUpsertStatement.Problem(options, container, dialect, logger);
        if (problem is not null)
            return Refused(containerName, problem.Message, logger).ToNewResult<MsSqlSetBasedBatch>();

        // The rows are read once; a value a date column cannot take is refused here, with MSSQL-21030, not left for the database to fail converting the staged rows (FDW-4726).
        var all = rows.Cast<object>().ToList();
        var refused = MsSqlDateValues.Refusal(container, options.WriteColumns, all, logger);
        if (refused is not null)
            return refused.ToNewResult<MsSqlSetBasedBatch>();

        var batch = new MsSqlUpsertStatement(options, container, dialect, BuildQualifiedTableName(path)).Batch(CreateCommand(string.Empty), all);
        return batch is null
            ? Refused(containerName, "a value source could not be rendered", logger).ToNewResult<MsSqlSetBasedBatch>()
            : GenericResult<MsSqlSetBasedBatch>.Success(batch);
    }

    private IGenericResult<SqlCommand> Refused(string containerName, string reason, ILogger logger)
    {
        MsSqlUpsertTranslatorLog.InvalidOptions(logger, _translatorName, containerName, reason);
        return Failed("InvalidUpsertOptions", "Reason", reason, logger);
    }

    private static IGenericResult<SqlCommand> Failed(string code, string detailName, string detail, ILogger logger) =>
        GenericResult<SqlCommand>.Failure(MsSqlDataResultCodes.ByName(code), logger, ResultDetails.Create(detailName, detail));
}
