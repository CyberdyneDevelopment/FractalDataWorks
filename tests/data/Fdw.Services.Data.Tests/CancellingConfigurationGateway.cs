using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a configuration gateway whose every read, write and transaction answers the caller's cancel, as the real gateway does when the token
/// the caller passed is cancelled. Given to a configuration provider, it makes that provider's reads answer the cancel through its own code, so a
/// service built on the provider can be tested with a cancel that came from the store.
/// </summary>
internal sealed class CancellingConfigurationGateway : IConfigurationGateway
{
    /// <inheritdoc />
    public string Id => nameof(CancellingConfigurationGateway);

    /// <inheritdoc />
    public string ServiceType => nameof(CancellingConfigurationGateway);

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public string ConnectionName => "PlatformConfiguration";

    /// <inheritdoc />
    public IReadOnlyList<IDataStore> DataStores => [];

    /// <inheritdoc />
    public Guid? SystemContextTenant => null;

    /// <inheritdoc />
    public Guid? ActiveTenant => null;

    /// <summary>Gets how many calls the gateway was asked to run.</summary>
    public int Calls { get; private set; }

    /// <summary>A strict gateway provider that answers this gateway for every name.</summary>
    /// <param name="gateway">The gateway the provider answers.</param>
    public static IConfigurationGatewayProvider Provider(CancellingConfigurationGateway gateway)
    {
        var provider = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway));
        return provider.Object;
    }

    /// <inheritdoc />
    public Task<Result<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default) => Cancel<T>();

    /// <inheritdoc />
    public Task<Result> Execute(IGenericCommand command, CancellationToken cancellationToken = default) => Cancel();

    /// <inheritdoc />
    public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) => Cancel<T>();

    /// <inheritdoc />
    public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default) => Cancel<T>();

    /// <inheritdoc />
    public Task<Result<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default) => Cancel<T>();

    /// <inheritdoc />
    public Task<Result<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default) => Cancel<T>();

    /// <inheritdoc />
    public Task<Result> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) => Cancel();

    /// <inheritdoc />
    public Task<Result<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
        => Cancel<IEnumerable<object>>();

    /// <inheritdoc />
    public Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Cancel<IRecordSource<DataRecord>>();

    /// <inheritdoc />
    public Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
        => Cancel<IRecordSource<DataRecord>>();

    /// <inheritdoc />
    public Task<Result<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
        => Cancel<IDataGatewayTransaction>();

    /// <inheritdoc />
    public void InvalidateCachedResults(DataStoreTarget target)
    {
    }

    private Task<Result<T>> Cancel<T>()
    {
        Calls++;
        return Task.FromResult(Cancels.Of<T>());
    }

    private Task<Result> Cancel()
    {
        Calls++;
        return Task.FromResult(Cancels.Plain());
    }
}
