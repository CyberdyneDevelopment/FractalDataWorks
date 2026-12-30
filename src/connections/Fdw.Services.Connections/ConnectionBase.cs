using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Timeouts;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Configuration;
using Fdw.Services.Connections.Abstractions.Logging;


namespace Fdw.Services.Connections;

/// <summary>
/// Abstract base class for all data connection service implementations.
/// Handles IDataCommand → TCommand translation and execution.
/// </summary>
/// <typeparam name="TCommand">The native command type returned by the translator (e.g., SqlCommand, HttpRequestMessage).</typeparam>
/// <typeparam name="TConfiguration">The configuration type for the connection service.</typeparam>
/// <typeparam name="TService">The concrete service type for logging and identification purposes.</typeparam>
/// <remarks>
/// <para>
/// Pattern matching hierarchy:
/// 1. ServiceBase: IGenericCommand → IDataCommand (TCommand = IDataCommand)
/// 2. ConnectionBase: IDataCommand → TCommand via translator (this class)
/// 3. Derived class: Implements Execute(TCommand) methods
/// </para>
/// <para>
/// For connections that support IDataCommand:
/// - Translator converts IDataCommand → TCommand (SqlCommand for MsSql, HttpRequestMessage for REST, etc.)
/// - Derived classes execute the native command type
/// </para>
/// </remarks>
public abstract class ConnectionBase<TCommand, TConfiguration, TService>
    : ServiceBase<IDataCommand, TConfiguration, TService>, IDataConnection
    where TConfiguration : class, IImplementationConfiguration
    where TService : class
{
    private IConnectionState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionBase{TCommand,TConfiguration,TService}"/> class.
    /// </summary>
    /// <param name="logger">The logger for this connection service.</param>
    /// <param name="configuration">The configuration for this connection service.</param>
    protected ConnectionBase(
        ILogger<TService>? logger,
        TConfiguration configuration)
        : base(logger, configuration)
    {
        _state = ConnectionStates.Created;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// False here, so a connection whose translator has no grouping never silently returns ungrouped
    /// rows for a grouped query. A connection whose translator builds a GROUP BY overrides it.
    /// </remarks>
    public virtual bool AggregatesInStore => false;

    /// <inheritdoc/>
    /// <remarks>
    /// False here, so a planner never sends a join to a connection whose translator writes none (a file, a remote API). A connection whose
    /// translator writes joins overrides it.
    /// </remarks>
    public virtual bool JoinsInStore => false;

    /// <summary>
    /// Tests connectivity to the underlying resource.
    /// Derived classes override this to perform actual connectivity testing.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result indicating whether the connection test succeeded.</returns>
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(50000, 119999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> TestConnection(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(Result.Succeeded());
    }

    /// <summary>
    /// Gets the translator for a given command type using TypeCollection lookup.
    /// Derived classes implement this to return the appropriate translator from their TypeCollection.
    /// </summary>
    /// <param name="commandType">The command type (e.g., "Query", "Insert").</param>
    /// <returns>The translator for the command type.</returns>
    protected abstract IDataCommandTranslator<TCommand> GetTranslator(string commandType);

    /// <summary>
    /// Executes a data command without container metadata.
    /// Connections require container metadata for translation and materialization.
    /// Use the container-aware overload via DataGateway instead.
    /// </summary>
    /// <param name="command">The data command to execute.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A failure result indicating that a container is required.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Execute(IDataCommand command, CancellationToken cancellationToken = default)
    {
        ConnectionLogger<TService>.TraceExecuteNoContainerEntry(Logger);
        return Task.FromResult<Result>(
            Failure.From(ConnectionLogger<TService>.ExecutionFailed(Logger)));
    }

    /// <summary>
    /// Executes a data command without container metadata.
    /// Connections require container metadata for translation and materialization.
    /// Use the container-aware overload via DataGateway instead.
    /// </summary>
    /// <typeparam name="T">The expected return type.</typeparam>
    /// <param name="command">The data command to execute.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A failure result indicating that a container is required.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<T>> Execute<T>(IDataCommand command, CancellationToken cancellationToken = default)
    {
        ConnectionLogger<TService>.TraceExecuteNoContainerEntry(Logger);
        return Task.FromResult<Result<T>>(
            Failure.From(ConnectionLogger<TService>.ExecutionFailed(Logger)));
    }

    /// <summary>
    /// Gives the native command the timeout its data command carries (FDW-3324).
    /// </summary>
    /// <param name="native">The native command the translator made.</param>
    /// <param name="timeout">The timeout the data command carries, longer than zero.</param>
    /// <param name="owner">Who set the limit, in the words a failure uses; empty when the command does not say.</param>
    /// <returns>A success once the native command carries the timeout; a failure for a kind of connection that cannot apply one.</returns>
    /// <remarks>
    /// Why the base refuses: a kind that does not override this cannot honour a command timeout, and running the command without it would
    /// ignore a limit someone set, so the command is refused and the failure says so. SQL Server, PostgreSQL and SQLite override it.
    /// </remarks>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result ApplyCommandTimeout(TCommand native, TimeSpan timeout, string owner)
        => Failure.From(ConnectionLogger<TService>.CommandTimeoutNotApplied(Logger, owner));

    /// <summary>
    /// Executes a data command against the unified container by translating to TCommand.
    /// ServiceBase already handled IGenericCommand → IDataCommand.
    /// Container is passed by DataGateway (not looked up internally).
    /// </summary>
    /// <typeparam name="T">The expected return type.</typeparam>
    /// <param name="command">The data command (already cast from IGenericCommand by ServiceBase).</param>
    /// <param name="container">The unified container (passed by DataGateway).</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the typed execution outcome.</returns>
    /// <remarks>
    /// A read that answers a list and finds nothing answers an empty list, never a None (ask feefdc1b): every gateway read reaches a
    /// connection here, so this is the one place that rule is kept for all of them.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual async Task<Result<T>> Execute<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken = default)
        => (await ExecuteOnContainer<T>(command, container, cancellationToken).ConfigureAwait(false)).EmptyWhenNone();

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteOnContainer<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        ConnectionLogger<TService>.TraceExecuteWithContainerEntry(Logger, command.CommandType);

        // Get translator for this command type via TypeCollection lookup
        var translator = GetTranslator(command.CommandType);

        if (string.Equals(translator.Name, "NotFound", StringComparison.Ordinal))
            return await ExecuteWithoutTranslator<T>(command, container, cancellationToken).ConfigureAwait(false);

        // The container's type states every operation the command performs, or the command is refused here, before anything is built or sent (FDW-6682).
        var translationResult = await TranslatorOperations.Translate(translator, command, container, Logger, () => translator.Translate(command, container, Logger, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!translationResult.HasSucceeded(out var translation) || translation == null)
        {
            // A translator that gave nothing is a failure stated here; a failure or a cancel passes up whole.
            return translationResult.IsNone
                ? Failure.From(ConnectionLogger<TService>.TranslationFailed(Logger))
                : translationResult.PassUp<T>();
        }

        // A command that carries a timeout of its own (FDW-3324) is given it before it runs, or refused by a kind that cannot apply one: a
        // limit someone set is never ignored.
        if (CommandTimeoutPolicy.TryGet(command, out var commandTimeout, out var commandTimeoutOwner))
        {
            var timed = ApplyCommandTimeout(translation, commandTimeout, commandTimeoutOwner);
            if (!timed.IsSuccess)
                return timed.PassUp<T>();
        }

        // A write that reports its unmatched keys (FDW-4988) answers a summary set and a set of keys, read apart; it is placed after the timeout, so its limit applies.
        if (UnmatchedKeysAnswer.Applies<T>(command))
        {
            var native = translation;
            return await UnmatchedKeysAnswer.Execute<T, TService>(command, Logger, token => ExecuteResultSets(native, container, token), cancellationToken).ConfigureAwait(false);
        }

        // A command that names columns to return answers the rows it wrote, and a result of rows asks for the rows a command
        // reads: the native command is run for rows, not for a count.
        if (command is IReturningCommand { ReturnColumns.Count: > 0 } || typeof(T) == typeof(global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>))
            return await ExecuteReturning<T>(command, translation, container, cancellationToken).ConfigureAwait(false);

        // Execute the native command type (SqlCommand, HttpRequestMessage, etc.)
        return await Execute<T>(translation, container, cancellationToken).ConfigureAwait(false);
    }

    // The columns come back as one dictionary for each row written, through the kind's own row reader (ExecuteRowsByType).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteReturning<T>(IDataCommand command, TCommand native, IStorageContainer container, CancellationToken cancellationToken)
    {
        if (typeof(T) != typeof(global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>))
            return Failure.From(ConnectionLogger<TService>.ReturnedColumnsResultNotRows(Logger, command.CommandType, typeof(T).Name));

        var rows = await ExecuteRowsByType(native, container, typeof(global::System.Collections.Generic.Dictionary<string, object?>), cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<T>();

        return Result<T>.Succeeded((T)(object)rowsValue!
            .Cast<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>()
            .ToList());
    }

    // A kind with no translator for a command runs the simpler commands it expands into (and, for a command that assembles
    // its own result, answers that result); a command that cannot expand fails by name.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteWithoutTranslator<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        // Why refused (FDW-4988): an expansion runs one command per row and answers a summed count, so it cannot tell a key that matched no row from one whose
        // write affected nothing; a write that reports its unmatched keys needs a kind that translates it.
        if (command is IReportsUnmatchedKeys { UnmatchedKeySample: not null })
            return Failure.From(ConnectionLogger<TService>.UnmatchedKeysNeedTranslator(Logger, command.CommandType, Configuration.Name));

        if (command is IAssembledExpandableDataCommand<T> assembled)
            return await ExecuteAssembledExpansion(assembled, container, cancellationToken).ConfigureAwait(false);

        return command is IExpandableDataCommand expandable
            ? await ExecuteExpansion<T>(expandable, container, cancellationToken).ConfigureAwait(false)
            : Failure.From(ConnectionLogger<TService>.TranslatorNotFound(Logger, command.CommandType));
    }

    // A command that assembles its own result runs its steps in one transaction when this connection can open one, so
    // either every step is done or none is; a connection that cannot, or that already runs inside a unit of work whose
    // transaction the steps belong to, runs them in order.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteAssembledExpansion<T>(IAssembledExpandableDataCommand<T> command, IDataContainer container, CancellationToken cancellationToken)
    {
        if (InUnitOfWork || this is not ITransactionalDataConnection transactional)
        {
            if (!InUnitOfWork)
                ConnectionLogger<TService>.ExpansionRunsWithoutTransaction(Logger, Configuration.Name, command.CommandType);

            ConnectionLogger<TService>.TraceExpansionTransaction(Logger, command.CommandType, false);
            return await CommandExpansion.RunAssembled(
                command,
                container,
                (step, token) => Execute<int>(step, container, token),
                (step, token) => Execute<global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>>(step, container, token),
                Logger,
                cancellationToken).ConfigureAwait(false);
        }

        var begun = await BeginAssembledUnit(transactional, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunValue))
            return begun.PassUp<T>();

        ConnectionLogger<TService>.TraceExpansionTransaction(Logger, command.CommandType, true);
        var scope = begunValue!;
        await using (scope.ConfigureAwait(false))
        {
            var result = await CommandExpansion.RunAssembled(
                command,
                container,
                (step, token) => scope.Execute<int>(step, container, token),
                (step, token) => scope.Execute<global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>>(step, container, token),
                Logger,
                cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                // The step's failure is the answer; a rollback that fails too is logged, never put in its place (FDW-8872).
                var rolledBack = await scope.Rollback(cancellationToken).ConfigureAwait(false);
                rolledBack.LogAndEnd(reason => ConnectionLogger<TService>.ExpansionRollbackFailed(Logger, command.CommandType, reason.Message));

                return result;
            }

            var committed = await scope.Commit(cancellationToken).ConfigureAwait(false);
            return !committed.IsSuccess ? committed.PassUp<T>() : result;
        }
    }

    // A kind with no translator for a command that declares an expansion runs the simpler commands it expands into,
    // each through the full lookup (so one may expand again). CommandExpansion holds the loop; a unit of work uses it too.
    // The steps run in one transaction when this connection can open one, so either every step is done or none is: the delete
    // and insert an upsert expands into never leave a row deleted when the insert fails (FDW-3601). A connection that already
    // runs inside a unit of work runs them in that unit's transaction, and one that cannot open a transaction (HTTP) runs them in order
    // and warns that a failed step leaves the steps before it in place.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteExpansion<T>(IExpandableDataCommand command, IDataContainer container, CancellationToken cancellationToken)
    {
        int? maxSerialInsert = Configuration is IDatabaseConnectionConfiguration database ? database.MaxSerialInsert : null;
        if (InUnitOfWork || this is not ITransactionalDataConnection transactional)
        {
            if (!InUnitOfWork)
                ConnectionLogger<TService>.ExpansionRunsWithoutTransaction(Logger, Configuration.Name, command.CommandType);

            ConnectionLogger<TService>.TraceCountedExpansionTransaction(Logger, command.CommandType, false);
            return await CommandExpansion.Run<T, TService>(
                command,
                container,
                (step, token) => Execute<int>(step, container, token),
                Logger,
                maxSerialInsert,
                cancellationToken).ConfigureAwait(false);
        }

        var begun = await BeginAssembledUnit(transactional, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunValue))
            return begun.PassUp<T>();

        ConnectionLogger<TService>.TraceCountedExpansionTransaction(Logger, command.CommandType, true);
        var scope = begunValue!;
        await using (scope.ConfigureAwait(false))
        {
            var result = await CommandExpansion.Run<T, TService>(
                command,
                container,
                (step, token) => scope.Execute<int>(step, container, token),
                Logger,
                maxSerialInsert,
                cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                // The step's failure is the answer; a rollback that fails too is logged, never put in its place (FDW-8872).
                var rolledBack = await scope.Rollback(cancellationToken).ConfigureAwait(false);
                rolledBack.LogAndEnd(reason => ConnectionLogger<TService>.ExpansionRollbackFailed(Logger, command.CommandType, reason.Message));

                return result;
            }

            var committed = await scope.Commit(cancellationToken).ConfigureAwait(false);
            return !committed.IsSuccess ? committed.PassUp<T>() : result;
        }
    }

    /// <summary>
    /// Executes a data command against the unified container.
    /// ServiceBase already handled IGenericCommand → IDataCommand.
    /// </summary>
    /// <param name="command">The data command (already cast from IGenericCommand by ServiceBase).</param>
    /// <param name="container">The unified container (passed by DataGateway).</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the execution outcome.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Execute(IDataCommand command, IDataContainer container, CancellationToken cancellationToken = default)
    {
        ConnectionLogger<TService>.TraceExecuteEntry(Logger, command.CommandType);

        var result = await Execute<object>(command, container, cancellationToken).ConfigureAwait(false);
        if (result.HasSucceeded(out _))
        {
            return Result.Succeeded();
        }

        // A failure or a cancel passes up whole; a failure always has a message.
        return result.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<global::System.Collections.Generic.IEnumerable<object>>> Execute(
        IDataCommand command, IDataContainer container, global::System.Type elementType, CancellationToken cancellationToken = default)
    {
        ConnectionLogger<TService>.TraceExecuteWithContainerEntry(Logger, command.CommandType);

        var translator = GetTranslator(command.CommandType);
        if (string.Equals(translator.Name, "NotFound", StringComparison.Ordinal))
            return Failure.From(ConnectionLogger<TService>.TranslatorNotFound(Logger, command.CommandType));

        var translationResult = await TranslatorOperations.Translate(translator, command, container, Logger, () => translator.Translate(command, container, Logger, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!translationResult.HasSucceeded(out var translation) || translation == null)
        {
            // A translator that gave nothing is a failure stated here; a failure or a cancel passes up whole.
            return translationResult.IsNone
                ? Failure.From(ConnectionLogger<TService>.TranslationFailed(Logger))
                : translationResult.PassUp<global::System.Collections.Generic.IEnumerable<object>>();
        }

        // A read of rows that finds none answers an empty list, never a None, as Execute<T> does (ask feefdc1b).
        return (await ExecuteRowsByType(translation, container, elementType, cancellationToken).ConfigureAwait(false)).EmptyWhenNone();
    }

    /// <summary>
    /// Executes a native command (SqlCommand, HttpRequestMessage, etc.) with container metadata.
    /// Derived classes implement this to handle their specific command type.
    /// </summary>
    /// <typeparam name="T">The expected return type.</typeparam>
    /// <param name="command">The native command to execute.</param>
    /// <param name="container">The container with schema metadata for result materialization.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the typed execution outcome.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<T>> Execute<T>(TCommand command, IStorageContainer container, CancellationToken cancellationToken);

    /// <summary>
    /// Executes a native command and materializes each result row as an object of
    /// <paramref name="elementType"/> using the element's generated mapper (no runtime reflection —
    /// the mapper is resolved by type name). The base implementation fails loud; transports that
    /// support row results (e.g. SQL) override it.
    /// </summary>
    /// <param name="command">The native command to execute.</param>
    /// <param name="container">The container with schema metadata for row materialization.</param>
    /// <param name="elementType">The element type whose generated mapper materializes each row.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the materialized rows as objects.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<global::System.Collections.Generic.IEnumerable<object>>> ExecuteRowsByType(
        TCommand command, IStorageContainer container, global::System.Type elementType, CancellationToken cancellationToken)
        => Task.FromResult<Result<IEnumerable<object>>>(Failure.From(ConnectionLogger<TService>.ExecutionFailed(Logger)));

    /// <summary>
    /// Executes a native command and reads each result set apart (FDW-4988), each row as a dictionary of its columns: the answer of a write that reports its
    /// unmatched keys is a summary set and a set of keys. The base implementation fails loud; a kind that can read result sets overrides it.
    /// </summary>
    /// <param name="command">The native command to execute.</param>
    /// <param name="container">The container the command writes to.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The result sets in the order the batch selected them, or why they could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyList<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>>>>> ExecuteResultSets(
        TCommand command, IStorageContainer container, CancellationToken cancellationToken)
        => Task.FromResult<Result<IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, object?>>>>>(Failure.From(ConnectionLogger<TService>.ResultSetsNotSupported(Logger, Configuration.Name)));

    /// <summary>
    /// Opens the unit of work an assembled command runs its steps in. A connection whose units cannot overlap overrides it to
    /// wait its turn; the default opens one at once.
    /// </summary>
    /// <param name="transactional">This connection, as the one that opens units of work.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The unit; or why it could not be opened.</returns>
    [ReturnsResultCodeRange(30000, 119999)]
    protected virtual Task<Result<IDataConnectionTransaction>> BeginAssembledUnit(
        ITransactionalDataConnection transactional, CancellationToken cancellationToken)
        => transactional.BeginTransaction(cancellationToken);

    /// <summary>
    /// Gets a value indicating whether this connection already runs inside a unit of work, so every command it runs
    /// belongs to that unit's transaction. A command that assembles its own result then runs its steps on this
    /// connection as they are, and does not open a transaction of its own that would commit apart from the unit's.
    /// A connection that is created for a unit of work overrides it; the default is <see langword="false"/>.
    /// </summary>
    protected virtual bool InUnitOfWork => false;

    /// <summary>
    /// Executes a native command (SqlCommand, HttpRequestMessage, etc.).
    /// Derived classes implement this to handle their specific command type.
    /// </summary>
    /// <param name="command">The native command to execute.</param>
    /// <param name="container">The data container context for the operation.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the execution outcome.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> Execute(TCommand command, IStorageContainer container, CancellationToken cancellationToken);
}
