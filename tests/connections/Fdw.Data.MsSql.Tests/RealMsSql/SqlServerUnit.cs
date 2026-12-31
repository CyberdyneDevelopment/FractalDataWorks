using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.MsSql.ErrorHandlers;
using Fdw.Services.Connections.Sql;
using Fdw.Services.Data.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A unit of work on one SQL Server transaction (FDW-8366). Each command runs through its own translator, bound to the connection's setting, and one that has none through
/// the framework's <see cref="CommandExpansion"/>, as in the reference connection's unit. Its isolation is the server's default.
/// </summary>
internal sealed class SqlServerUnit : IDataGatewayTransaction
{
    // The connection's setting of the most rows an insert runs as ordinary SQL.
    private const int MaxSerialInsert = 200;

    private readonly SqlServerConfigurationGateway _gateway;
    private readonly SqlConnection _connection;
    private readonly SqlTransaction _transaction;
    private readonly bool _isUnitOfWork;
    private int _steps;

    /// <summary>Initializes a new instance of the <see cref="SqlServerUnit"/> class.</summary>
    /// <param name="gateway">The gateway the unit was begun on.</param>
    /// <param name="connection">The unit's own open connection.</param>
    /// <param name="transaction">The transaction on it.</param>
    /// <param name="isUnitOfWork">Whether the caller began the unit, and not the gateway for one statement.</param>
    internal SqlServerUnit(SqlServerConfigurationGateway gateway, SqlConnection connection, SqlTransaction transaction, bool isUnitOfWork)
    {
        _gateway = gateway;
        _connection = connection;
        _transaction = transaction;
        _isUnitOfWork = isUnitOfWork;
        IsActive = true;
    }

    /// <inheritdoc/>
    public bool IsActive { get; private set; }

    /// <inheritdoc/>
    public async Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        if (command is IQueryCommand { ClaimsRows: true })
            await _gateway.BeforeClaiming();

        if (command is not IQueryCommand)
            await BeforeStep();

        return await Run<T>(command, _gateway.Container(target), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Result> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => (await Execute<int>(command, target, cancellationToken)).WithoutValue();

    /// <inheritdoc/>
    public async Task<Result> Commit(CancellationToken cancellationToken = default)
    {
        await BeforeStep();
        if (_isUnitOfWork)
            await _gateway.BeforeCommitting();

        await _gateway.Calls.Time("commit", async () =>
        {
            await _transaction.CommitAsync(cancellationToken);
            return true;
        });
        IsActive = false;
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    public async Task<Result> Rollback(CancellationToken cancellationToken = default)
    {
        // SQL Server has already ended the transaction of a deadlock's victim.
        if (_transaction.Connection is not null)
            await _transaction.RollbackAsync(cancellationToken);

        IsActive = false;
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        IsActive = false;
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private Task BeforeStep() => _isUnitOfWork && _gateway.OnUnitStep is { } happens ? happens(++_steps) : Task.CompletedTask;

    private async Task<Result<T>> Run<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        var translator = MsSqlDataCommandTranslators.ByName(command.CommandType);
        if (translator != MsSqlDataCommandTranslators.NotFound)
        {
            // The connection's own rule: an insert of more rows than either setting allows is copied in bulk.
            if (command is IDatabaseConnectionCommand routed && container is IStorageContainer stored && routed.ReroutesToBulk(0)
                && routed.ReroutesToBulk(Math.Min(MaxSerialInsert, MsSqlInsertTranslator.RowsPerRequest(stored, _gateway.MaxParameters))))
            {
                return await RunBulk<T>(command, stored, cancellationToken);
            }

            var bound = _gateway.BindsSettings ? SettingsBoundTranslator<SqlCommand>.Bind(translator, new TranslationSettings(_gateway.MaxParameters)) : translator;
            return await RunNative<T>(bound, command, container, cancellationToken);
        }

        return command is IAssembledExpandableDataCommand<T> assembled
            ? await CommandExpansion.RunAssembled(
                assembled,
                container,
                (step, token) => Run<int>(step, container, token),
                (step, token) => Run<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(step, container, token),
                NullLogger<SqlServerUnit>.Instance,
                cancellationToken)
            : Failure.From(new GenericMessage($"{command.CommandType} has no translator and does not expand into a {typeof(T).Name}"));
    }

    private async Task<Result<T>> RunBulk<T>(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken)
    {
        var plan = MsSqlInsertTranslator.Plan(command, container, NullLogger<MsSqlInsertTranslator>.Instance);
        if (!plan.HasSucceeded(out var planned) || planned is null)
            return plan.PassUp<T>();

        var statement = $"BULK INSERT {planned.Destination}";
        _gateway.Sent(statement);
        try
        {
            return Result<T>.Succeeded((T)(object)await _gateway.Calls.Time(
                statement, () => MsSqlBulkCopy.Write(planned, new MsSqlBulkCopySettings(1000, 300, TableLock: false), _connection, _transaction, cancellationToken)));
        }
        catch (SqlException exception)
        {
            return Refused<T>(exception);
        }
    }

    private async Task<Result<T>> RunNative<T>(
        IDataCommandTranslator<SqlCommand> translator, IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        var translated = await translator.Translate(command, container, NullLogger.Instance, cancellationToken);
        if (!translated.HasSucceeded(out var translatedValue))
            return translated.PassUp<T>();

        await using var native = translatedValue!;
        native.Connection = _connection;
        native.Transaction = _transaction;
        _gateway.Sent(native.CommandText);
        try
        {
            if (typeof(T) == typeof(int))
                return Result<T>.Succeeded((T)(object)await _gateway.Calls.Time(native.CommandText, () => native.ExecuteNonQueryAsync(cancellationToken)));

            return await _gateway.Calls.Time(native.CommandText, async () =>
            {
                await using var reader = await native.ExecuteReaderAsync(cancellationToken);
                return await SqlServerRows.ReadAs<T>(reader, container, cancellationToken);
            });
        }
        catch (SqlException exception)
        {
            return Refused<T>(exception);
        }
    }

    // Answered as the connection answers it, so a caller can tell a deadlock victim from other errors.
    private Result<T> Refused<T>(SqlException exception)
    {
        _gateway.Raised(exception.Number);
        return SqlErrorHandlers.Failed(exception, [new GenericMessage($"SQL Server error {exception.Number}: {exception.Message}")]);
    }
}
