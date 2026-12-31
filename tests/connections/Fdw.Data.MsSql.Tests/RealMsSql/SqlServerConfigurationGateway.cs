using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Data.SqlClient;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A configuration gateway over a real SQL Server, for one host of a test (FDW-8366). It caches nothing. A test can have the host wait, or
/// do something else, just before it retires a version or commits.
/// </summary>
internal sealed class SqlServerConfigurationGateway : IConfigurationGateway, IConfigurationGatewayProvider
{
    private readonly Func<Task<SqlConnection>> _open;

    /// <summary>Initializes a new instance of the <see cref="SqlServerConfigurationGateway"/> class.</summary>
    /// <param name="store">The store.</param>
    /// <param name="open">Opens a connection to the store's database.</param>
    internal SqlServerConfigurationGateway(IDataStore store, Func<Task<SqlConnection>> open)
    {
        DataStores = [store];
        _open = open;
    }

    /// <summary>Gets or sets what happens just before this host claims a member (FDW-9487), in the unit of its write; it runs once.</summary>
    internal Func<Task>? OnClaiming { get; set; }

    /// <summary>Gets or sets what happens just before this host commits a unit of work; it runs once.</summary>
    internal Func<Task>? OnCommitting { get; set; }

    /// <summary>Gets or sets what happens just before each write and the commit of a unit of work, given its number in the unit (FDW-10398).</summary>
    internal Func<int, Task>? OnUnitStep { get; set; }

    /// <summary>Gets or sets a value indicating whether a statement is translated with the connection's setting, as a connection does.</summary>
    internal bool BindsSettings { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a statement sent outside a unit is kept, as a host keeps it (FDW-9996); a test's read leaves it off.</summary>
    internal bool KeepsSingleStatements { get; set; }

    /// <summary>Gets or sets the connection's MaxParametersBeforeTempTable: an insert that needs more parameters is copied in bulk, and a longer key list goes into a temporary table.</summary>
    internal int MaxParameters { get; set; } = 50;

    /// <summary>Gets the statements sent to SQL Server, in order.</summary>
    internal List<string> Statements { get; } = [];

    /// <summary>Gets the number of units of work begun.</summary>
    internal int Units { get; private set; }

    /// <summary>Gets the numbers of the errors SQL Server raised.</summary>
    internal List<int> Errors { get; } = [];

    /// <summary>Gets the calls made to SQL Server, with their times.</summary>
    internal ServerCalls Calls { get; } = new();

    /// <inheritdoc/>
    public string ConnectionName => UsersDatabaseFixture.StoreName;

    /// <inheritdoc/>
    public IReadOnlyList<IDataStore> DataStores { get; }

    /// <inheritdoc/>
    public Guid? SystemContextTenant => null;

    /// <inheritdoc/>
    public Guid? ActiveTenant { get; init; }

    /// <inheritdoc/>
    public int KeyChunkSize => 1000;

    /// <inheritdoc/>
    string IPlatformService.Id => nameof(SqlServerConfigurationGateway);

    /// <inheritdoc/>
    string IPlatformService.ServiceType => "DataGateway";

    /// <inheritdoc/>
    bool IPlatformService.IsAvailable => true;

    /// <inheritdoc/>
    public Result<IConfigurationGateway> Get(string connectionName) => Result<IConfigurationGateway>.Succeeded(this);

    /// <inheritdoc/>
    public Result Register(IConfigurationGateway gateway) => throw new NotSupportedException();

    /// <inheritdoc/>
    public void InvalidateCachedResults(DataStoreTarget target)
    {
    }

    /// <inheritdoc/>
    public async Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        await using var unit = await Begin(isUnitOfWork: false, cancellationToken);
        var answer = await unit.Execute<T>(command, target, cancellationToken);
        if (KeepsSingleStatements)
            await unit.Commit(cancellationToken);
        else
            await unit.Rollback(cancellationToken);

        return answer;
    }

    /// <inheritdoc/>
    public Task<Result<T>> Execute<T>(
        IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
        => Execute<T>(command, target, cancellationToken);

    /// <inheritdoc/>
    public async Task<Result<IDataGatewayTransaction>> BeginTransaction(
        string connectionName, CancellationToken cancellationToken = default)
        => Result<IDataGatewayTransaction>.Succeeded(await Begin(isUnitOfWork: true, cancellationToken));

    /// <inheritdoc/>
    public Task<Result> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<Result<IEnumerable<object>>> Execute(
        IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<Result<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<Result<T>> Execute<T>(
        IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    Task<Result<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    Task<Result> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <summary>Adds a statement sent to SQL Server.</summary>
    /// <param name="statement">The statement.</param>
    internal void Sent(string statement)
    {
        lock (Statements)
            Statements.Add(statement);
    }

    /// <summary>Adds an error SQL Server raised.</summary>
    /// <param name="number">The number of the error.</param>
    internal void Raised(int number)
    {
        lock (Errors)
            Errors.Add(number);
    }

    /// <summary>The container a command is addressed to.</summary>
    /// <param name="target">The address.</param>
    /// <returns>The container.</returns>
    internal IDataContainer Container(DataStoreTarget target)
        => DataStores[0].Paths.Single(path => string.Equals(path.Name, target.Path, StringComparison.Ordinal))
            .Containers.Single(container => string.Equals(container.Name, target.Container, StringComparison.Ordinal));

    /// <summary>Runs, once, what the test has happen before a member is claimed.</summary>
    /// <returns>A task that ends when it has happened.</returns>
    internal Task BeforeClaiming()
    {
        var happens = OnClaiming;
        OnClaiming = null;
        return happens is null ? Task.CompletedTask : happens();
    }

    /// <summary>Runs, once, what the test has happen before a commit.</summary>
    /// <returns>A task that ends when it has happened.</returns>
    internal Task BeforeCommitting()
    {
        var happens = OnCommitting;
        OnCommitting = null;
        return happens is null ? Task.CompletedTask : happens();
    }

    private async Task<SqlServerUnit> Begin(bool isUnitOfWork, CancellationToken cancellationToken)
    {
        Units++;
        var connection = await Calls.Time("open a connection", _open);
        var transaction = await Calls.Time("begin a transaction", async () => await connection.BeginTransactionAsync(cancellationToken));
        return new SqlServerUnit(this, connection, (SqlTransaction)transaction, isUnitOfWork);
    }
}
