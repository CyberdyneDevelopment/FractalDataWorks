using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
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
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Sqlite;

/// <summary>
/// Translates DeleteCommand to a SQLite DELETE statement. A command with no filter deletes every row only when it says
/// AllRows; without it the command is refused (<see cref="DeleteScope"/>, FDW-3660). A command that carries soft-delete options flags the rows instead (an UPDATE
/// that sets the deleted-flag column).
/// </summary>
[TypeOption(typeof(SqliteDataCommandTranslators), "Delete", RestrictToCurrentCompilation = true)]
public sealed class SqliteDeleteTranslator : SqliteDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteDeleteTranslator"/> class.
    /// </summary>
    public SqliteDeleteTranslator()
        : base("Delete")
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
        if (command is IFilterableCommand filterableCommand)
            return Translate(filterableCommand, container, logger.ForOwner<SqliteDeleteTranslator>(), cancellationToken);

        return Task.FromResult<Result<SqliteCommand>>(
            Failure.From(SqliteDataResultCodes.ByName("InvalidCommandType"), logger));
    }

    /// <summary>
    /// Translates an <see cref="IFilterableCommand"/> to a SQLite DELETE statement.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static — overload resolution requires instance method")]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<SqliteCommand>> Translate(
        IFilterableCommand command,
        IStorageContainer container,
        ILogger<SqliteDeleteTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("ContainerNull"), logger));

            if (container.Path is not IDatabasePath dbPath)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger));

            // A delete states its rows: a filter, soft-delete options, or AllRows. One with none is never sent (FDW-3660).
            if (DeleteScope.Problem(command) is { } problem)
                return Task.FromResult<Result<SqliteCommand>>(Failure.From(DeleteScopeLog<SqliteDeleteTranslator>.Refused(logger, container.Name, problem)));

            // Soft-delete options this target cannot take answer their own coded message, never an exception's text (FDW-6952).
            if (command is ISoftDeletableCommand { SoftDelete: { } soft })
                return Task.FromResult(SoftDeleteProblem(soft, container, dbPath.Dialect, logger) is { } softProblem
                    ? Failure.From(softProblem)
                    : Result<SqliteCommand>.Succeeded(BuildSoftDeleteStatement(dbPath, container, soft, command.Filter, logger)));

            return Task.FromResult(Result<SqliteCommand>.Succeeded(command.Filter is { Root: not null } filter
                    ? BuildDeleteStatement(dbPath, filter)
                    : CreateCommand($"DELETE FROM {BuildQualifiedTableName(dbPath)}")));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog<SqliteDataCommandTranslatorBase>.TranslationFailed(TranslatorLogger, ex, "Delete", ex.Message);
            return Task.FromResult<Result<SqliteCommand>>(
                Failure.From(SqliteDataResultCodes.ByName("DeleteTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static SqliteCommand BuildSoftDeleteStatement(
        IDatabasePath dbPath,
        IStorageContainer container,
        SoftDeleteOptions soft,
        IFilterExpression? filter,
        ILogger<SqliteDeleteTranslator> logger)
    {
        var command = CreateCommand(string.Empty);
        command.CommandText = BuildSoftDeleteUpdate(
            BuildQualifiedTableName(dbPath),
            dbPath.Dialect,
            soft,
            container,
            "CURRENT_TIMESTAMP",
            filter is { Root: not null } ? BuildWhereClause(filter, dbPath.Dialect, (n, v) => AddParameter(command, n, v)) : null,
            (n, v) => AddParameter(command, n, v),
            logger);
        return command;
    }

    private static SqliteCommand BuildDeleteStatement(IDatabasePath dbPath, IFilterExpression filter)
    {
        var dialect = dbPath.Dialect;
        var sql = $"DELETE FROM {BuildQualifiedTableName(dbPath)}";
        var command = CreateCommand(sql);
        var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddParameter(command, n, v));
        command.CommandText += $" WHERE {whereClause}";
        return command;
    }
}
