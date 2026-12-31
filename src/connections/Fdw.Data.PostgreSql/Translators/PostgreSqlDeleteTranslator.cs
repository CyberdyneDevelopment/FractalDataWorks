using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Data.PostgreSql.Logging;
using Fdw.Data.PostgreSql.Results;
using Fdw.Data.PostgreSql.Translators;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Fdw.Data.PostgreSql;

/// <summary>
/// Translates DeleteCommand to PostgreSQL DELETE statement.
/// </summary>
/// <remarks>
/// <para>
/// Builds PostgreSQL DELETE statements with:
/// <list type="bullet">
/// <item>DELETE FROM - container's physical name with double-quoted identifiers</item>
/// <item>WHERE clause - from the Filter expression, when the command has one</item>
/// </list>
/// </para>
/// <para>
/// A command with no filter deletes every record only when it says AllRows; without it the command is refused
/// (<see cref="DeleteScope"/>, FDW-3660).
/// </para>
/// <para>
/// A command that carries soft-delete options flags the rows instead (an UPDATE that sets the deleted-flag column).
/// </para>
/// </remarks>
[TypeOption(typeof(PostgreSqlDataCommandTranslators), "Delete", RestrictToCurrentCompilation = true)]
public sealed class PostgreSqlDeleteTranslator : PostgreSqlDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlDeleteTranslator"/> class.
    /// </summary>
    public PostgreSqlDeleteTranslator()
        : base("Delete")
    {
    }

    /// <summary>
    /// Base Translate - dispatches to typed overload or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<NpgsqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IFilterableCommand filterableCommand)
        {
            return Translate(filterableCommand, container, logger.ForOwner<PostgreSqlDeleteTranslator>(), cancellationToken);
        }

        return Task.FromResult<Result<NpgsqlCommand>>(
            Failure.From(PostgreSqlTranslatorLog<PostgreSqlDeleteTranslator>.InvalidCommandType(
                    logger.ForOwner<PostgreSqlDeleteTranslator>(),
                    "PostgreSqlDeleteTranslator",
                    "IFilterableCommand",
                    command.GetType().Name)));
    }

    /// <summary>
    /// Translates an IFilterableCommand to a PostgreSQL DELETE statement.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static - overload resolution pattern requires instance method")]
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<NpgsqlCommand>> Translate(
        IFilterableCommand command,
        IStorageContainer container,
        ILogger<PostgreSqlDeleteTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("ContainerNull"), logger));
            }

            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult<Result<NpgsqlCommand>>(
                    Failure.From(PostgreSqlDataResultCodes.ByName("InvalidContainerPath"), logger));
            }

            // A delete states its rows: a filter, soft-delete options, or AllRows. One with none is never sent (FDW-3660).
            if (DeleteScope.Problem(command) is { } problem)
                return Task.FromResult<Result<NpgsqlCommand>>(Failure.From(DeleteScopeLog<PostgreSqlDeleteTranslator>.Refused(logger, container.Name, problem)));

            // Soft-delete options this target cannot take answer their own coded message, never an exception's text (FDW-6952).
            if (command is ISoftDeletableCommand { SoftDelete: { } soft })
                return Task.FromResult(SoftDeleteProblem(soft, container, dbPath.Dialect, logger) is { } softProblem
                    ? Failure.From(softProblem)
                    : Result<NpgsqlCommand>.Succeeded(BuildSoftDeleteStatement(dbPath, container, soft, command.Filter, logger)));

            return Task.FromResult(Result<NpgsqlCommand>.Succeeded(command.Filter is { Root: not null } filter
                    ? BuildDeleteStatement(dbPath, filter)
                    : CreateCommand($"DELETE FROM {BuildQualifiedTableName(dbPath)}")));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<NpgsqlCommand>>(
                Failure.From(PostgreSqlDataResultCodes.ByName("DeleteTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// Builds the UPDATE that flags the rows a soft delete selects instead of removing them.
    /// </summary>
    private static NpgsqlCommand BuildSoftDeleteStatement(
        IDatabasePath dbPath,
        IStorageContainer container,
        SoftDeleteOptions soft,
        IFilterExpression? filter,
        ILogger<PostgreSqlDeleteTranslator> logger)
    {
        var command = CreateCommand(string.Empty);
        command.CommandText = BuildSoftDeleteUpdate(
            BuildQualifiedTableName(dbPath),
            dbPath.Dialect,
            soft,
            container,
            "now()",
            filter is { Root: not null } ? BuildWhereClause(filter, dbPath.Dialect, (n, v) => AddParameter(command, n, v)) : null,
            (n, v) => AddParameter(command, n, v),
            logger);
        return command;
    }

    /// <summary>
    /// Builds a complete PostgreSQL DELETE statement.
    /// </summary>
    private static NpgsqlCommand BuildDeleteStatement(
        IDatabasePath dbPath,
        IFilterExpression filter)
    {
        var dialect = dbPath.Dialect;
        var sql = $"DELETE FROM {BuildQualifiedTableName(dbPath)}";

        var command = CreateCommand(sql);

        var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddParameter(command, n, v));
        command.CommandText += $" WHERE {whereClause}";

        return command;
    }
}
