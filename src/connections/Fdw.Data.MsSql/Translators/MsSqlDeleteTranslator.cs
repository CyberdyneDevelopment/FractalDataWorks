using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.Data.MsSql.Translators;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Connections.Sql;

namespace Fdw.Data.MsSql;

/// <summary>
/// Translates DeleteCommand to T-SQL DELETE statement.
/// </summary>
/// <remarks>
/// <para>
/// Builds T-SQL DELETE statements with:
/// <list type="bullet">
/// <item>DELETE FROM - container's physical name</item>
/// <item>WHERE clause - from the Filter expression, when the command has one</item>
/// </list>
/// </para>
/// <para>
/// A command with no filter and no soft delete deletes every record only when it says AllRows; without it the command is refused
/// (<see cref="DeleteScope"/>, FDW-3660).
/// </para>
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "Delete", RestrictToCurrentCompilation = true)]
public sealed class MsSqlDeleteTranslator : MsSqlDataCommandTranslatorBase
{
    /// <summary>
    /// The error number the sweep of a staged key set raises when the stage does not hold the rows the load appended (FDW-4956): a user error number
    /// (50000 and up) the connection's error handlers claim, so the refusal reaches the caller as its own code and no row is flagged.
    /// </summary>
    public const int StageRowCountMismatchError = 51956;

    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlDeleteTranslator"/> class.
    /// </summary>
    public MsSqlDeleteTranslator()
        : base("Delete")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: a DELETE (or the UPDATE that flags a soft delete, which a delete states as Delete).</remarks>
    public override IReadOnlyList<string> Operations => ["Delete"];

    /// <summary>
    /// Base Translate - dispatches to typed overload or returns error for invalid command types.
    /// </summary>
    [ReturnsResultCodes(20100, 21007, 21030, 91000, 91003, 91010)]
    [ReturnsResultCodeRange(20000, 20001)]
    [ReturnsResultCodeRange(21040, 21041)]
    [ReturnsResultCodeRange(22080, 22104)]
    public override Task<Result<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (command is IFilterableCommand filterableCommand)
        {
            return Translate(filterableCommand, container, logger.ForOwner<MsSqlDeleteTranslator>(), cancellationToken);
        }

        return Task.FromResult<Result<SqlCommand>>(
            Failure.From(MsSqlTranslatorLog<MsSqlDeleteTranslator>.InvalidCommandType(
                    logger.ForOwner<MsSqlDeleteTranslator>(),
                    "MsSqlDeleteTranslator",
                    "IFilterableCommand",
                    command.GetType().Name)));
    }

    /// <summary>
    /// Translates an IFilterableCommand to a T-SQL DELETE statement.
    /// Overload resolution ensures this method is called for DeleteCommand instances.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static - overload resolution pattern requires instance method")]
    [ReturnsResultCodes(20100, 21007, 21030, 91003, 91010)]
    [ReturnsResultCodeRange(20000, 20001)]
    [ReturnsResultCodeRange(21040, 21041)]
    [ReturnsResultCodeRange(22080, 22104)]
    public Task<Result<SqlCommand>> Translate(
        IFilterableCommand command,
        IStorageContainer container,
        ILogger<MsSqlDeleteTranslator> logger,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlDataResultCodes.ByName("ContainerNull"), logger));
            }

            // Validate container path is a database path
            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult<Result<SqlCommand>>(
                    Failure.From(MsSqlDataResultCodes.ByName("InvalidContainerPath"), logger));
            }

            // A delete states its rows: a filter, soft-delete options, or AllRows. One with none is never sent (FDW-3660).
            if (DeleteScope.Problem(command) is { } problem)
                return Task.FromResult<Result<SqlCommand>>(Failure.From(DeleteScopeLog<MsSqlDeleteTranslator>.Refused(logger, container.Name, problem)));

            // A filter value a date column cannot be compared with is refused here, with its own code, not sent to SQL Server as a parameter (FDW-4726).
            var refused = MsSqlDateValues.Refusal(container.Name, container.Schema.Fields, command.Filter, logger);
            if (!refused.IsSuccess)
                return Task.FromResult(refused.PassUp<SqlCommand>());

            // A soft delete flags rows instead of removing them (FDW-1107).
            var soft = MsSqlSoftDeleteSql.For(command, container, dbPath.Dialect, allowAbsentSet: true, logger);
            if (soft.Applies || soft.Problem is not null)
            {
                return Task.FromResult(SoftDelete(command, dbPath, soft, logger));
            }

            // A command with no filter reaches here only with AllRows, so it deletes every row
            return Task.FromResult(Result<SqlCommand>.Succeeded(command.Filter is { Root: not null } filter
                    ? BuildDeleteStatement(dbPath, filter)
                    : CreateCommand($"DELETE FROM {BuildQualifiedTableName(dbPath)}")));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<SqlCommand>>(
                Failure.From(MsSqlDataResultCodes.ByName("DeleteTranslationFailed"), logger, ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// Translates a delete that carries soft-delete options: the rows the filter matches and the mode selects (the marker
    /// matches, or the keys are absent from the source set) are flagged deleted instead of removed.
    /// </summary>
    /// <remarks>A refusal answers the reason's own coded message (FDW-6952): CMDDATA-22080..22104 for the options, MSSQL-21040..21041 for the staged keys.</remarks>
    [ReturnsResultCodes(21007)]
    [ReturnsResultCodeRange(22080, 22104)]
    [ReturnsResultCodeRange(21040, 21041)]
    private static Result<SqlCommand> SoftDelete(IFilterableCommand command, IDatabasePath dbPath, MsSqlSoftDeleteFragments soft, ILogger logger)
    {
        if (soft.Problem is { } problem)
            return Failure.From(problem);

        // The soft-delete mode is itself the row selector (a marker or an absent-key set), so no filter is required.
        var filter = command.Filter?.Root is null ? null : command.Filter;
        var dialect = dbPath.Dialect;
        return MsSqlSoftDeleteSql.BuildDelete(
            BuildQualifiedTableName(dbPath),
            dialect,
            soft,
            filter,
            (statement, conditions) => BuildWhereClause(conditions, dialect, (n, v) => AddFilterParameter(statement, n, v), "t"));
    }

    /// <summary>
    /// Builds a complete T-SQL DELETE statement.
    /// </summary>
    private static SqlCommand BuildDeleteStatement(
        IDatabasePath dbPath,
        IFilterExpression filter)
    {
        var dialect = dbPath.Dialect;

        // Build DELETE statement
        var sql = $"DELETE FROM {BuildQualifiedTableName(dbPath)}";

        // Get SqlCommand
        var command = CreateCommand(sql);

        // Build WHERE clause from filter
        var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddFilterParameter(command, n, v));
        command.CommandText += $" WHERE {whereClause}";

        return command;
    }
}
