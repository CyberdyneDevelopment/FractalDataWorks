using System.Collections.Generic;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.Data.MsSql.Translators;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Connections.Sql;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql;

/// <summary>
/// Translates an <c>InsertCommand</c>, one row or many, into batched multi-row INSERT statements for SQL Server.
/// </summary>
/// <remarks>
/// The statements are what a connection runs serially, up to its configured <c>MaxSerialInsert</c> rows. Above that the connection
/// takes its bulk copy, which <see cref="Plan"/> prepares from the same rows and the same columns.
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "Insert", RestrictToCurrentCompilation = true)]
public sealed partial class MsSqlInsertTranslator : MsSqlDataCommandTranslatorBase
{
    /// <summary>Initializes a new instance of the <see cref="MsSqlInsertTranslator"/> class.</summary>
    public MsSqlInsertTranslator()
        : base("Insert")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: an INSERT.</remarks>
    public override IReadOnlyList<string> Operations => ["Insert"];

    /// <inheritdoc/>
    public override Task<IGenericResult<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var source = Source(command, container, logger);
            if (source.IsFailure)
                return Task.FromResult(source.ToNewResult<SqlCommand>());

            MsSqlInsertTranslatorLog.Translating(logger, container.Name);

            // The rows are read once and checked before any statement is built: a value a date column cannot take is refused here, with its own code, not left for SQL Server (FDW-4726).
            var (dbPath, rows) = source.Value!;
            var entities = rows.Cast<object>().ToList();
            var refused = MsSqlDateValues.Refusal(container.Name, InsertColumns.Supplied(InsertableFields(container), entities), entities, logger);
            if (refused is not null)
                return Task.FromResult(refused.ToNewResult<SqlCommand>());

            return Task.FromResult(GenericResult<SqlCommand>.Success(
                BuildBatchedInsertStatements(container, dbPath, entities, ReturnedColumnsOf(command, container))));
        }
        catch (Exception ex)
        {
            MsSqlInsertTranslatorLog.InsertTranslationFailed(
                logger, ex, container.Name, ex.Message);
            return Task.FromResult(
                GenericResult<SqlCommand>.Failure(
                    MsSqlDataResultCodes.ByName("InsertTranslationFailed"), logger,
                    ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static IGenericResult<InsertSource> Source(IDataCommand command, IStorageContainer? container, ILogger logger)
    {
        if (container == null)
        {
            return GenericResult<InsertSource>.Failure(MsSqlDataResultCodes.ByName("ContainerNull"), logger);
        }

        if (container.Path is not IDatabasePath dbPath)
        {
            MsSqlInsertTranslatorLog.InvalidContainerPath(
                logger, container.Name);
            return GenericResult<InsertSource>.Failure(MsSqlDataResultCodes.ByName("InvalidContainerPath"), logger);
        }

        var dataObj = GetCommandData(command);
        if (dataObj == null)
        {
            MsSqlInsertTranslatorLog.MissingInputData(
                logger, "InsertCommand", container.Name);
            return GenericResult<InsertSource>.Failure(
                MsSqlDataResultCodes.ByName("MissingInputData"), logger,
                ResultDetails.Create("CommandType", "InsertCommand"));
        }

        if (dataObj is not IEnumerable rows)
        {
            MsSqlInsertTranslatorLog.InvalidDataType(
                logger, container.Name, dataObj.GetType().Name);
            return GenericResult<InsertSource>.Failure(
                MsSqlDataResultCodes.ByName("InvalidDataType"), logger,
                ResultDetails.Create("TranslatorName", "MsSqlInsertTranslator", "ActualType", dataObj.GetType().Name));
        }

        return GenericResult<InsertSource>.Success(new InsertSource(dbPath, rows));
    }

    private sealed record InsertSource(IDatabasePath Path, IEnumerable Rows);
}
