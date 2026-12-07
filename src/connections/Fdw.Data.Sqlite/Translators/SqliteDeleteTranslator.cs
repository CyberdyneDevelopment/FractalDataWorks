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
    public override Task<IGenericResult<SqliteCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IFilterableCommand filterableCommand)
            return Translate(filterableCommand, container, logger, cancellationToken);

        return Task.FromResult(
            GenericResult<SqliteCommand>.Failure(SqliteDataResultCodes.ByName("InvalidCommandType"), logger));
    }

    /// <summary>
    /// Translates an <see cref="IFilterableCommand"/> to a SQLite DELETE statement.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static — overload resolution requires instance method")]
    public Task<IGenericResult<SqliteCommand>> Translate(
        IFilterableCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
                return Task.FromResult(GenericResult<SqliteCommand>.Failure(SqliteDataResultCodes.ByName("ContainerNull"), logger));

            if (container.Path is not IDatabasePath dbPath)
                return Task.FromResult(GenericResult<SqliteCommand>.Failure(SqliteDataResultCodes.ByName("InvalidContainerPath"), logger));

            // A delete states its rows: a filter, soft-delete options, or AllRows. One with none is never sent (FDW-3660).
            if (DeleteScope.Problem(command) is { } problem)
                return Task.FromResult(GenericResult<SqliteCommand>.Failure(DeleteScopeLog.Refused(logger, container.Name, problem)));

            if (command is ISoftDeletableCommand { SoftDelete: { } soft })
                return Task.FromResult(GenericResult<SqliteCommand>.Success(BuildSoftDeleteStatement(dbPath, container, soft, command.Filter, logger)));

            return Task.FromResult(GenericResult<SqliteCommand>.Success(
                command.Filter is { Root: not null } filter
                    ? BuildDeleteStatement(dbPath, filter)
                    : CreateCommand($"DELETE FROM {BuildQualifiedTableName(dbPath)}")));
        }
        catch (Exception ex)
        {
            SqliteConnectionLog.TranslationFailed(TranslatorLogger, ex, "Delete", ex.Message);
            return Task.FromResult(
                GenericResult<SqliteCommand>.Failure(
                    SqliteDataResultCodes.ByName("DeleteTranslationFailed"), logger,
                    ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    private static SqliteCommand BuildSoftDeleteStatement(
        IDatabasePath dbPath,
        IStorageContainer container,
        SoftDeleteOptions soft,
        IFilterExpression? filter,
        ILogger logger)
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
