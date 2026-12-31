using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.DataSets;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Builders;
using Fdw.Services.Data.Etl;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A data store behind a real gateway (FDW-11100). Its containers are those the store builder makes: <c>Orders</c> and <c>Invoices</c> ask for nothing,
/// <c>Payroll</c> asks for <see cref="PayrollPermission"/>, and <c>Staff</c> has the privileged column <c>TaxNumber</c>. <c>Invoices</c> has a normal
/// column of that name. The path <see cref="Archive"/> holds a second <c>Orders</c>, which asks for <see cref="PayrollPermission"/>.
/// </summary>
internal sealed class GuardedCompany
{
    /// <summary>The data store.</summary>
    public const string Store = "Company";

    /// <summary>The permission a reader of <c>Payroll</c> holds.</summary>
    public const string PayrollPermission = "payroll:read";

    /// <summary>The permission a reader of privileged columns holds.</summary>
    public const string PrivilegedPermission = "columns:read-privileged";

    /// <summary>The path most containers are in.</summary>
    public const string Path = "dbo";

    /// <summary>The path of the closed <c>Orders</c>.</summary>
    public const string Archive = "archive";

    private readonly Guid _connectionId = Guid.CreateVersion7();
    private readonly Mock<IDataStoreProvider> _stores = new();
    private readonly Mock<IDataConnectionProvider> _connections = new();

    private GuardedCompany()
    {
    }

    /// <summary>Gets how many commands reached the connection.</summary>
    public int Reached { get; private set; }

    /// <summary>Builds the store.</summary>
    /// <param name="policies">The policies of the path <see cref="Path"/>.</param>
    public static async Task<GuardedCompany> Build(params string[] policies)
    {
        var company = new GuardedCompany();
        await company.Serve(policies).ConfigureAwait(false);
        company.Connect();
        return company;
    }

    /// <summary>A target of one of the containers.</summary>
    /// <param name="container">The container.</param>
    public static DataStoreTarget Target(string container) => new(Store, Path, container);

    /// <summary>A source over one of the containers.</summary>
    /// <param name="container">The container, whose name the source has too.</param>
    /// <param name="priority">The source's place.</param>
    /// <param name="mappings">The data set's fields and the columns they come from.</param>
    public static DataSetSourceConfiguration Source(string container, int priority, params (string Logical, string Physical)[] mappings)
    {
        var source = FederatedDataSetTypeTests.Source(container, container, mappings);
        source.DataStoreName = Store;
        source.PathValue = Path;
        source.Priority = priority;
        source.SupportsPredicatePushdown = true;
        return source;
    }

    /// <summary>A gateway over the store.</summary>
    /// <param name="etl">Whether it is the ETL gateway.</param>
    /// <param name="caller">The caller of the flow.</param>
    /// <param name="dataSet">The data set the gateway finds by its name, if any.</param>
    public async Task<IDataGateway> Gateway(bool etl, IAuthenticationContext caller, IDataSetImplementationConfiguration? dataSet = null)
    {
        var settings = FederationSettingsConfiguration.Read(
            Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings()), NullLogger<GuardedCompany>.Instance);
        settings.HasSucceeded(out var federation).ShouldBeTrue(settings.CurrentMessage);

        var dataSets = new Mock<IDataSetConfigurationProvider>();
        if (dataSet is not null)
        {
            dataSets.Setup(p => p.Get(dataSet.Name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(dataSet));
        }

        var limits = new Mock<IConnectionLimitResolver>();
        limits.Setup(l => l.Resolve(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Result<IReadOnlyList<ConnectionLimitConfiguration>>.Succeeded([]));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.Setup(a => a.Current).Returns(caller);

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(_connections.Object);
        services.AddSingleton(Mock.Of<IPlatformConnectionProvider>());
        services.AddSingleton(_stores.Object);
        services.AddSingleton(dataSets.OwnedBy(PlatformTenants.GlobalTenant).Object);
        services.AddSingleton(StoreRows());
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
            PrivilegedReadPermission = PrivilegedPermission,
        });
        built.HasSucceeded(out var gateway).ShouldBeTrue(built.CurrentMessage);
        return gateway.ShouldBeAssignableTo<IDataGateway>().ShouldNotBeNull();
    }

    private static DataContainerConfiguration Container(string name, string? permission, params DataContainerFieldConfiguration[] fields) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = name,
        TypeId = "Endpoint",
        RequiredPermission = permission,
        Fields = [.. fields],
    };

    private static DataContainerFieldConfiguration Field(string name, int ordinal, bool privileged = false) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = name,
        Ordinal = ordinal,
        DatumTypeId = DatumTypes.ByName(privileged ? "Privileged" : "Attribute").Id,
    };

    // One row, whose every value is the text 1.
    private static FederatedDataSetTypeTests.Records Rows(IDataContainer container)
    {
        var schema = new RecordSchema([.. container.Schema.Fields.OfType<Fdw.Data.Abstractions.IDataField>()]);
        return new FederatedDataSetTypeTests.Records(schema, [[.. schema.Fields.Select(_ => (object?)"1")]]);
    }

    private async Task Serve(string[] policies)
    {
        var builder = new GenericDataStoreBuilder(FormatTypes.NotFound);
        builder.Configure(new DataStoreImplementationConfiguration
        {
            Id = Guid.CreateVersion7(),
            ConnectionId = _connectionId,
            Name = Store,
            Paths =
            [
                new DataPathConfiguration
                {
                    Id = Guid.CreateVersion7(),
                    Name = Path,
                    PathValue = Path,
                    Policies = [.. policies.Select(policy => new DataPathPolicyConfiguration { PolicyName = policy })],
                    Containers =
                    [
                        Container("Orders", null, Field("Id", 0), Field("Amount", 1)),
                        Container("Payroll", PayrollPermission, Field("Id", 0), Field("Salary", 1)),
                        Container("Staff", null, Field("Id", 0), Field("Name", 1), Field("TaxNumber", 2, privileged: true)),
                        Container("Invoices", null, Field("Id", 0), Field("TaxNumber", 1)),
                    ],
                },
                new DataPathConfiguration
                {
                    Id = Guid.CreateVersion7(),
                    Name = Archive,
                    PathValue = Archive,
                    Containers = [Container("Orders", PayrollPermission, Field("Id", 0), Field("Amount", 1))],
                },
            ],
        }).IsSuccess.ShouldBeTrue();

        var built = await builder.Build(TestContext.Current.CancellationToken).ConfigureAwait(false);
        built.HasSucceeded(out var store).ShouldBeTrue(built.CurrentMessage);
        foreach (var container in store.ShouldNotBeNull().Paths.SelectMany(path => path.Containers))
        {
            var name = container.Name;
            var path = container.Parent.Name;
            _stores.Setup(s => s.Get(Store, path, name, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataContainer>.Succeeded(container));
            _stores.Setup(s => s.Get(Store, path, name, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataContainer>.Succeeded(container));
        }

        _stores.Setup(s => s.GetReference(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(Store, _connectionId, DeclaredByHost: false)));
    }

    private void Connect()
    {
        var none = Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([]);
        var unit = new Mock<IDataConnectionTransaction>();
        unit.Setup(u => u.IsActive).Returns(true);
        unit.Setup(u => u.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => Reached++).ReturnsAsync(none);

        var connection = new Mock<ITransactionalDataConnection>();
        connection.As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => Reached++)
            .ReturnsAsync((IDataCommand _, IDataContainer container, CancellationToken _) => Result<IRecordSource<DataRecord>>.Succeeded(Rows(container)));
        connection.Setup(c => c.AggregatesInStore).Returns(true);
        connection.Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => Reached++).ReturnsAsync(none);
        connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnectionTransaction>.Succeeded(unit.Object));

        _connections.Setup(c => c.Get(_connectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));
        _connections.Setup(c => c.Get<IDataConnection>(Store, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));
    }

    // The store's own row, which a read of the store asks for its connection.
    private IDomainConfigurationProvider<IDataStoreImplementationConfiguration> StoreRows()
    {
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.Setup(s => s.ConnectionId).Returns(_connectionId);
        var rows = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        rows.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));
        rows.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));
        return rows.Object;
    }

    // No mapping has a transformation attached: the resolver reads the attachments and finds none.
    private static FieldMappingTransformationResolver Transformations()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<FieldMappingTransformationConfiguration>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
    }
}
