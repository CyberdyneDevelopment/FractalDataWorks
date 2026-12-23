using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>
/// The data gateway a data test's steps are given: a query goes to the run's gateway, and every other command is refused before it gets there.
/// </summary>
/// <remarks>
/// Why what is allowed is stated and not what is refused: a script, a vectorized command and a transaction carry nothing that marks them as a
/// write, so a list of writes would let them through. A step added later is covered without a check of its own.
/// </remarks>
internal sealed class ReadOnlyDataGateway : IDataGateway
{
    private readonly IDataGateway _gateway;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ReadOnlyDataGateway"/> class.</summary>
    /// <param name="gateway">The gateway the queries go to.</param>
    /// <param name="logger">The logger of the run.</param>
    public ReadOnlyDataGateway(IDataGateway gateway, ILogger logger)
    {
        _gateway = gateway;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Id => _gateway.Id;

    /// <inheritdoc />
    public string ServiceType => _gateway.ServiceType;

    /// <inheritdoc />
    public bool IsAvailable => _gateway.IsAvailable;

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.Execute<T>(command, target, cancellationToken) : Refuse<T>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.Execute<T>(command, target, useCache, cancellationToken) : Refuse<T>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.Execute<T>(command, target, cancellationToken) : Refuse<T>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default) =>
        Refuse<T>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.Execute<T>(command, cancellationToken) : Refuse<T>("the data gateway");

    /// <inheritdoc />
    public Task<IGenericResult> Execute(IGenericCommand command, CancellationToken cancellationToken = default) =>
        command is IQueryCommand
            ? _gateway.Execute(command, cancellationToken)
            : Task.FromResult(GenericResult.Failure(DataTestRunLog.WriteRefused(_logger, "the data gateway")));

    /// <inheritdoc />
    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.OpenRecordSource(command, target, cancellationToken) : Refuse<IRecordSource<DataRecord>>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default) =>
        command is IQueryCommand ? _gateway.OpenRecordSource(command, target, cancellationToken) : Refuse<IRecordSource<DataRecord>>(Words(target));

    /// <inheritdoc />
    public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default) =>
        Refuse<IDataGatewayTransaction>($"the connection '{connectionName}'");

    /// <inheritdoc />
    public void InvalidateCachedResults(DataStoreTarget target) => _gateway.InvalidateCachedResults(target);

    private static string Words(DataSetTarget target) => $"the data set '{target.DataSet}'";

    private static string Words(DataStoreTarget target) => $"the container '{target.DataStore}/{target.Path}/{target.Container}'";

    private Task<IGenericResult<T>> Refuse<T>(string target) =>
        Task.FromResult<IGenericResult<T>>(GenericResult<T>.Failure(DataTestRunLog.WriteRefused(_logger, target)));
}
