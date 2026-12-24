using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections;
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
    // The connection's setting, which a statement with a key list cannot be translated without. No list here is as long as this.
    private static readonly TranslationSettings Settings = new(50);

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
    public async Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        if (command is IQueryCommand { ClaimsRows: true })
            await _gateway.BeforeClaiming();

        if (command is not IQueryCommand)
            await BeforeStep();

        return await Run<T>(command, _gateway.Container(target), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => await Execute<int>(command, target, cancellationToken);

    /// <inheritdoc/>
    public async Task<IGenericResult> Commit(CancellationToken cancellationToken = default)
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
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Rollback(CancellationToken cancellationToken = default)
    {
        // SQL Server has already ended the transaction of a deadlock's victim.
        if (_transaction.Connection is not null)
            await _transaction.RollbackAsync(cancellationToken);

        IsActive = false;
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        IsActive = false;
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private Task BeforeStep() => _isUnitOfWork && _gateway.OnUnitStep is { } happens ? happens(++_steps) : Task.CompletedTask;

    private async Task<IGenericResult<T>> Run<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        var translator = MsSqlDataCommandTranslators.ByName(command.CommandType);
        if (translator != MsSqlDataCommandTranslators.NotFound)
        {
            var bound = _gateway.BindsSettings ? SettingsBoundTranslator<SqlCommand>.Bind(translator, Settings) : translator;
            return await RunNative<T>(bound, command, container, cancellationToken);
        }

        return command is IAssembledExpandableDataCommand<T> assembled
            ? await CommandExpansion.RunAssembled(
                assembled,
                container,
                (step, token) => Run<int>(step, container, token),
                (step, token) => Run<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(step, container, token),
                NullLogger.Instance,
                cancellationToken)
            : GenericResult<T>.Failure(new GenericMessage($"{command.CommandType} has no translator and does not expand into a {typeof(T).Name}"));
    }

    private async Task<IGenericResult<T>> RunNative<T>(
        IDataCommandTranslator<SqlCommand> translator, IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        var translated = await translator.Translate(command, container, NullLogger.Instance, cancellationToken);
        if (translated.IsFailure)
            return translated.ToNewResult<T>();

        await using var native = translated.Value!;
        native.Connection = _connection;
        native.Transaction = _transaction;
        _gateway.Sent(native.CommandText);
        try
        {
            if (typeof(T) == typeof(int))
                return GenericResult<T>.Success((T)(object)await _gateway.Calls.Time(native.CommandText, () => native.ExecuteNonQueryAsync(cancellationToken)));

            return await _gateway.Calls.Time(native.CommandText, async () =>
            {
                await using var reader = await native.ExecuteReaderAsync(cancellationToken);
                return await SqlServerRows.ReadAs<T>(reader, container, cancellationToken);
            });
        }
        catch (SqlException exception)
        {
            _gateway.Raised(exception.Number);
            return GenericResult<T>.Failure(new GenericMessage($"SQL Server error {exception.Number}: {exception.Message}"));
        }
    }
}
