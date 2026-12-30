using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.PostgreSql.Results;
using Fdw.Data.PostgreSql.Translators;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Npgsql;
using Fdw.Services.Connections.Sql;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.PostgreSql;

/// <summary>
/// Translates an <c>InsertCommand</c>, one row or many, into batched multi-row INSERT statements for PostgreSQL.
/// </summary>
/// <remarks>
/// The statements are what a connection runs serially, up to its configured <c>MaxSerialInsert</c> rows. Above that the connection
/// streams the rows through a binary COPY, which <see cref="Plan"/> prepares from the same rows and the same columns.
/// </remarks>
[TypeOption(typeof(PostgreSqlDataCommandTranslators), "Insert", RestrictToCurrentCompilation = true)]
public sealed partial class PostgreSqlInsertTranslator : PostgreSqlDataCommandTranslatorBase
{
    /// <summary>Initializes a new instance of the <see cref="PostgreSqlInsertTranslator"/> class.</summary>
    public PostgreSqlInsertTranslator()
        : base("Insert")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21000, 21005, 91001, 91010)]
    [ReturnsResultCodeRange(20000, 20001)]
    public override Task<Result<NpgsqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var source = Source(command, container, logger);
            if (!source.HasSucceeded(out var sourceValue))
                return Task.FromResult(source.PassUp<NpgsqlCommand>());

            var (dbPath, rows) = sourceValue!;
            return Task.FromResult(Result<NpgsqlCommand>.Succeeded(BuildBatchedInsertStatements(container, dbPath, rows, ReturnedColumnsOf(command, container))));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<NpgsqlCommand>>(
                Failure.From(PostgreSqlDataResultCodes.ByName("InsertTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    [ReturnsResultCodes(21000, 21005)]
    [ReturnsResultCodeRange(20000, 20001)]
    private static Result<InsertSource> Source(IDataCommand command, IStorageContainer? container, ILogger logger)
    {
        if (container == null)
            return Failure.From(PostgreSqlDataResultCodes.ByName("ContainerNull"), logger);

        if (container.Path is not IDatabasePath dbPath)
            return Failure.From(PostgreSqlDataResultCodes.ByName("InvalidContainerPath"), logger);

        var dataObj = GetCommandData(command);
        if (dataObj == null)
        {
            return Failure.From(PostgreSqlDataResultCodes.ByName("MissingInputData"), logger, ResultDetails.Create("CommandType", "InsertCommand"));
        }

        return dataObj is IEnumerable rows
            ? Result<InsertSource>.Succeeded(new InsertSource(dbPath, rows))
            : Failure.From(PostgreSqlDataResultCodes.ByName("InvalidDataType"), logger, ResultDetails.Create("TranslatorName", "PostgreSqlInsertTranslator", "ActualType", dataObj.GetType().Name));
    }

    private sealed record InsertSource(IDatabasePath Path, IEnumerable Rows);
}
