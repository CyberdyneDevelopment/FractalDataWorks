using System;
using System.Collections.Generic;
using System.Threading;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Connections;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7096: what the data store endpoints read and write, as strict stand-ins that answer real results: one store, <see cref="Name"/>, read by
/// name (with and without its children), a write the caller's tenant may make, its store writes and its item owners (none). A test changes one
/// answer to a cancel and checks what the endpoint answers.
/// </summary>
internal sealed class DataStoreEndpointStandIns
{
    /// <summary>The name of the one store.</summary>
    public const string Name = "OpsDb";

    /// <summary>The durable id of the one store.</summary>
    public static readonly Guid StoreId = Guid.Parse("7096da7a-0000-0000-0000-0000000000d1");

    private static readonly Guid ConnectionId = Guid.Parse("7096da7a-0000-0000-0000-0000000000c1");

    /// <summary>Initializes a new instance of the <see cref="DataStoreEndpointStandIns"/> class.</summary>
    public DataStoreEndpointStandIns()
    {
        Stores.Setup(s => s.Get(Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IDataStoreImplementationConfiguration>.Succeeded(Store()));
        Stores.Setup(s => s.Get(Name, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IDataStoreImplementationConfiguration>.Succeeded(Store()));
        Stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        Writes.Setup(w => w.UpdateStore(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        Writes.Setup(w => w.DeleteStore(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        Ownership.Setup(o => o.Owners(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreItemOwners>.Succeeded(new DataStoreItemOwners(Guid.Empty, new Dictionary<Guid, DataStoreItemOwner>(), new Dictionary<Guid, DataStoreItemOwner>())));
    }

    /// <summary>Gets the data store provider the endpoint is given.</summary>
    public Mock<IDataStoreConfigurationProvider> Stores { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the store writes the endpoint resolves.</summary>
    public Mock<IDataStoreWrites> Writes { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the item ownership the endpoint resolves.</summary>
    public Mock<IDataStoreItemOwnership> Ownership { get; } = new(MockBehavior.Strict);

    /// <summary>The store the provider holds: no paths.</summary>
    public static DataStoreImplementationConfiguration Store() => new()
    {
        Id = StoreId,
        Name = Name,
        Domain = "DataStore",
        Implementation = "MsSql",
        ConnectionId = ConnectionId,
        Paths = [],
    };

    /// <summary>The request services: the store writes, the item ownership and FastEndpoints' own logger.</summary>
    public Action<DefaultHttpContext> Services()
        => ctx => ctx.AddTestServices(s =>
        {
            s.AddSingleton(Writes.Object);
            s.AddSingleton(Ownership.Object);
            s.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
            s.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        });
}
