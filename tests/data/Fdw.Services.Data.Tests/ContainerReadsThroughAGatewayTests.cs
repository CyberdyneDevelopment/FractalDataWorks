using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Etl;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// Both data gateways, the standard one and the ETL one, refuse a read of a container that states who may read it before the read reaches a connection, on its own
/// and inside a unit of work. Which reads are refused is <see cref="ContainerReadsTests"/>.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class ContainerReadsThroughAGatewayTests
{
    private const string Store = "Company";
    private static readonly DataStoreTarget Target = new(Store, "dbo", "Payroll");

    private readonly Guid _connectionId = Guid.CreateVersion7();
    private int _reached;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReadIsRefusedBeforeItReachesTheConnection(bool etl)
    {
        var gateway = await Gateway(etl, ContainerReadsTests.Caller());

        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(new QueryCommand<Dictionary<string, object?>>(), Target, TestContext.Current.CancellationToken);

        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        _reached.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHolderOfThePermissionReachesTheConnection(bool etl)
    {
        var gateway = await Gateway(etl, ContainerReadsTests.Caller(permissions: ["payroll:read"]));

        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(new QueryCommand<Dictionary<string, object?>>(), Target, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        _reached.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReadInAUnitOfWorkIsRefusedToo(bool etl)
    {
        (await ReadInAUnit(etl, ContainerReadsTests.Caller())).FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101000");
        _reached.ShouldBe(0);

        var admitted = await ReadInAUnit(etl, ContainerReadsTests.Caller(permissions: ["payroll:read"]));
        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
        _reached.ShouldBe(1);
    }

    [Fact]
    public async Task AReadMovedToAnAddressThePolicyDeniesIsRefused()
    {
        var caller = ContainerReadsTests.Caller();
        var gateway = (await Gateway(etl: true, caller, OfTheTenant($"files/{caller.ActiveTenantId:D}"))).ShouldBeOfType<EtlDataGateway>();

        var declared = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(new QueryCommand<Dictionary<string, object?>>(), Target, TestContext.Current.CancellationToken);
        declared.IsSuccess.ShouldBeTrue(declared.CurrentMessage);

        var moved = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>(), Target, $"files/{Guid.CreateVersion7():D}", null, TestContext.Current.CancellationToken);
        moved.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("CONTAINERREAD-101031");
        _reached.ShouldBe(1);
    }

    // A container at an address, under a path that admits a caller only where the address names the caller's tenant.
    private static IDataContainer OfTheTenant(string address)
    {
        var parent = new Mock<IGuardedDataPath>();
        parent.SetupGet(p => p.Name).Returns("dbo");
        parent.SetupGet(p => p.Policies).Returns([new DataPathPolicy("TenantScoped", null)]);
        var physical = new Mock<IReaddressablePath>();
        physical.SetupGet(p => p.PathValue).Returns(address);
        physical.Setup(p => p.Readdress(It.IsAny<string?>(), It.IsAny<string?>())).Returns((string? path, string? _) => Mock.Of<IPath>(moved => moved.PathValue == path));
        var container = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        container.SetupGet(c => c.Name).Returns("Payroll");
        container.SetupGet(c => c.Parent).Returns(parent.Object);
        container.SetupGet(c => c.Path).Returns(physical.Object);
        return container.Object;
    }

    private async Task<Result<IEnumerable<Dictionary<string, object?>>>> ReadInAUnit(bool etl, IAuthenticationContext caller)
    {
        var gateway = await Gateway(etl, caller);
        var opened = await gateway.BeginTransaction(Store, TestContext.Current.CancellationToken);
        opened.HasSucceeded(out var transaction).ShouldBeTrue(opened.CurrentMessage);
        await using var unit = transaction.ShouldNotBeNull();
        return await unit.Execute<IEnumerable<Dictionary<string, object?>>>(new QueryCommand<Dictionary<string, object?>>(), Target, TestContext.Current.CancellationToken);
    }

    private async Task<IDataGateway> Gateway(bool etl, IAuthenticationContext caller, IDataContainer? declared = null)
    {
        var host = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        var settings = FederationSettingsConfiguration.Read(host, NullLogger<ContainerReadsThroughAGatewayTests>.Instance);
        settings.HasSucceeded(out var federation).ShouldBeTrue(settings.CurrentMessage);

        var container = declared ?? await ContainerReadsTests.Container("Payroll");
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(s => s.GetReference(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(Store, _connectionId, DeclaredByHost: false)));
        stores.Setup(s => s.Get(Store, "dbo", "Payroll", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataContainer>.Succeeded(container));

        var rows = Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([]);
        var unit = new Mock<IDataConnectionTransaction>();
        unit.Setup(u => u.IsActive).Returns(true);
        unit.Setup(u => u.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => _reached++).ReturnsAsync(rows);
        var connection = new Mock<ITransactionalDataConnection>();
        connection.Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => _reached++).ReturnsAsync(rows);
        connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnectionTransaction>.Succeeded(unit.Object));
        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(c => c.Get(_connectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));
        connections.Setup(c => c.Get<IDataConnection>(Store, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));

        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.Setup(s => s.ConnectionId).Returns(_connectionId);
        var storeProvider = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        storeProvider.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));
        storeProvider.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));
        var limits = new Mock<IConnectionLimitResolver>();
        limits.Setup(l => l.Resolve(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Result<IReadOnlyList<ConnectionLimitConfiguration>>.Succeeded([]));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.Setup(a => a.Current).Returns(caller);

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(connections.Object);
        services.AddSingleton(Mock.Of<IPlatformConnectionProvider>());
        services.AddSingleton(stores.Object);
        services.AddSingleton(Mock.Of<IDataSetConfigurationProvider>());
        services.AddSingleton(storeProvider.Object);
        services.AddSingleton(limits.Object);
        services.AddSingleton(new ConnectionLimitCounterStore());
        services.AddSingleton(Transformations());
        services.AddSingleton(FederatedDataSetTypeTests.Joins(ignoresCase: true));
        services.AddSingleton(federation.ShouldNotBeNull());
        services.AddSingleton(accessor.Object);
        await using var provider = services.BuildServiceProvider();

        IDataGatewayFactory factory = etl ? ActivatorUtilities.CreateInstance<EtlDataGatewayFactory>(provider) : ActivatorUtilities.CreateInstance<DataGatewayFactory>(provider);
        var built = factory.Create((IGenericConfiguration)new MainDataGatewayConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "Main",
            Domain = "DataGateway",
            Implementation = "Main",
            IsEnabled = true,
        });
        built.HasSucceeded(out var gateway).ShouldBeTrue(built.CurrentMessage);
        return gateway.ShouldBeAssignableTo<IDataGateway>().ShouldNotBeNull();
    }

    private static FieldMappingTransformationResolver Transformations()
    {
        var gateways = Mock.Of<IConfigurationGatewayProvider>();
        return new FieldMappingTransformationResolver(
            gateways,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
    }
}
