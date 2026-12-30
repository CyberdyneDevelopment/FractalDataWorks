using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Tests.Federation;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.PrivilegedColumns;

/// <summary>
/// The steps of PrivilegedColumns.feature (FDW-8718). The container's schema is the real <see cref="ContainerSchema"/> over fields typed as the scenarios say;
/// the gateway is the one the standard factory builds, over a stand-in connection that records whether a read reached it.
/// </summary>
[Binding]
internal sealed class PrivilegedColumnsSteps : IDisposable
{
    private const string Store = "Sales";
    private const string Container = "Orders";

    private readonly CapturingLoggerFactory _log = new();
    private readonly Guid _connectionId = Guid.CreateVersion7();
    private IContainerSchema? _schema;
    private QueryCommand<Dictionary<string, object?>> _query = new();
    private string? _permissionNamed;
    private IAuthenticationContext? _caller;
    private bool _reached;
    private Result<IEnumerable<Dictionary<string, object?>>>? _read;
    private IReadOnlyList<IField> _returned = [];

    public void Dispose() => _log.Dispose();

    [Given("an orders container whose TenantId is typed Privileged, CreatedBy Metadata and Notes Descriptive")]
    public void TheContainer()
        => _schema = new ContainerSchema
        {
            Fields =
            [
                Field("Id", "Identifier"),
                Field("Name", "Attribute"),
                Field("CreatedBy", "Metadata"),
                Field("Notes", "Descriptive"),
                Field("TenantId", "Privileged"),
            ],
        };

    [Given("the gateway names {string} as the permission for a privileged read")]
    public void TheGatewayNames(string permission) => _permissionNamed = permission;

    [Given("the gateway names no permission for a privileged read")]
    public void TheGatewayNamesNone() => _permissionNamed.ShouldBeNull();

    [Given("the caller holds {string}")]
    public void TheCallerHolds(string permission) => _caller = Caller(isSystem: false, permission);

    [Given("no caller is established")]
    public void NoCaller() => _caller.ShouldBeNull();

    [Given("the caller is the system context")]
    public void TheSystemContext() => _caller = Caller(isSystem: true);

    [When("a read asks for nothing extra")]
    public void AskNothing() => Returned(new QueryCommand<Dictionary<string, object?>>());

    [When("a read asks for metadata")]
    public void AskMetadata() => Returned(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Metadata) });

    [When("a read asks for metadata, descriptions and keys")]
    public void AskAllButPrivileged()
        => Returned(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Metadata, DatumTypes.Descriptive, DatumTypes.DbKey) });

    [When("a read asks for the privileged columns")]
    public void AskPrivileged() => Returned(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Privileged) });

    [When("a read returns the datum types {string}")]
    public void ReturnTypes(string names) => Returned(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = Types(names) });

    [When("a read leaves out the datum types {string}")]
    public void LeaveOutTypes(string names) => Returned(new QueryCommand<Dictionary<string, object?>> { LeftOutDatumTypes = Types(names) });

    [When("the caller reads ordered by {string} through the gateway")]
    public Task ReadOrdered(string column)
        => Read(new QueryCommand<Dictionary<string, object?>>
        {
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = column, Direction = SortDirections.Ascending }] },
        });

    [Then("no shipped datum type returns the privileged column by default")]
    public static void PrivilegedIsNoDefault()
    {
        DatumTypes.Privileged.IsDefaultResult.ShouldBeFalse();
        DatumTypes.DefaultsAnd().ShouldNotContain(type => type.Name == "Privileged");
    }

    [When("the caller reads returning the datum types {string} through the gateway")]
    public Task ReadReturning(string names) => Read(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = Types(names) });

    [When("the caller reads leaving out the datum types {string} through the gateway")]
    public Task ReadLeavingOut(string names) => Read(new QueryCommand<Dictionary<string, object?>> { LeftOutDatumTypes = Types(names) });

    [When("the caller reads returning {string} and leaving out {string} through the gateway")]
    public Task ReadStatingBoth(string returned, string leftOut)
        => Read(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = Types(returned), LeftOutDatumTypes = Types(leftOut) });

    [When("the caller reads returning an invented datum type through the gateway")]
    public Task ReadReturningAnInventedType()
        => Read(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = [Mock.Of<IDatumType>(type => type.Name == "Invented")] });

    [When("the caller reads asking for the privileged columns through the gateway")]
    public Task ReadAskingPrivileged() => Read(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Privileged) });

    [When("the caller reads asking for metadata through the gateway")]
    public Task ReadAskingMetadata() => Read(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Metadata) });

    [When("the caller reads projecting {string} through the gateway")]
    public Task ReadProjecting(string column)
        => Read(new QueryCommand<Dictionary<string, object?>>
        {
            Projection = new ProjectionExpression { Fields = [new ProjectionField { PropertyName = column }] },
        });

    [When("the caller reads filtering on {string} through the gateway")]
    public Task ReadFiltering(string column)
        => Read(new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = Guid.CreateVersion7() },
            },
        });

    [Then("the columns the read returns are {string}")]
    public void ColumnsAre(string names)
        => string.Join(", ", _returned.Select(field => field.Name)).ShouldBe(names);

    [Then("the read reached the connection")]
    public void Reached()
    {
        var read = _read.ShouldNotBeNull();
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        _reached.ShouldBeTrue();
    }

    [Then("the read did not reach the connection")]
    public void NotReached() => _reached.ShouldBeFalse();

    [Then("the read is refused with code {string}")]
    public void Refused(string code)
    {
        var read = _read.ShouldNotBeNull();
        read.IsFailure.ShouldBeTrue();
        read.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe(code);
    }

    private static IField Field(string name, string datumType)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.Role).Returns(DatumTypes.ByName(datumType));
        return field.Object;
    }

    private static IAuthenticationContext Caller(bool isSystem, params string[] permissions)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.Setup(c => c.IsSystemContext).Returns(isSystem);
        caller.Setup(c => c.IsAuthenticated).Returns(true);
        caller.Setup(c => c.UserId).Returns(Guid.CreateVersion7().ToString("D"));
        caller.Setup(c => c.Permissions).Returns(permissions);
        return caller.Object;
    }

    // What the schema returns for the read, as a translator asks it.
    private void Returned(QueryCommand<Dictionary<string, object?>> query)
        => _returned = _schema.ShouldNotBeNull().GetReturnedFields(query.ReturnedDatumTypes, query.LeftOutDatumTypes);

    private static IDatumType[] Types(string names)
        => [.. names.Split(", ").Select(DatumTypes.ByName)];

    private async Task Read(QueryCommand<Dictionary<string, object?>> query)
    {
        _query = query;
        var host = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        var settings = FederationSettingsConfiguration.Read(host, NullLogger<PrivilegedColumnsSteps>.Instance);
        settings.IsSuccess.ShouldBeTrue(settings.CurrentMessage);

        var container = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        container.Setup(c => c.Name).Returns(Container);
        container.Setup(c => c.Schema).Returns(_schema.ShouldNotBeNull());
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(s => s.Get(Store, "dbo", Container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataContainer>.Succeeded(container.Object));
        // Why a None: the store is a user store, which no host declares. 1.x's loose mock answered null for it; a loose mock of a union
        // answers a default, which holds no case (FDW-8212).
        stores.Setup(s => s.GetReference(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.NoValue());

        var connection = new Mock<IDataConnection>();
        connection.Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => _reached = true)
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([]));
        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(c => c.Get(_connectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));

        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.Setup(s => s.ConnectionId).Returns(_connectionId);
        var storeProvider = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        storeProvider.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));

        var limits = new Mock<IConnectionLimitResolver>();
        limits.Setup(l => l.Resolve(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Result<IReadOnlyList<ConnectionLimitConfiguration>>.Succeeded([]));

        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.Setup(a => a.Current).Returns(_caller);

        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(_log);
        services.AddSingleton(connections.Object);
        services.AddSingleton(Mock.Of<IPlatformConnectionProvider>());
        services.AddSingleton(stores.Object);
        services.AddSingleton(Mock.Of<IDataSetConfigurationProvider>());
        services.AddSingleton(storeProvider.Object);
        services.AddSingleton(limits.Object);
        services.AddSingleton(new ConnectionLimitCounterStore());
        services.AddSingleton(Transformations());
        services.AddSingleton(FederatedDataSetTypeTests.Joins(ignoresCase: true));
        services.AddSingleton(settings.ShouldHaveSucceeded().ShouldNotBeNull());
        services.AddSingleton(accessor.Object);
        services.AddSingleton<IDataGatewayFactory, DataGatewayFactory>();
        await using var provider = services.BuildServiceProvider();

        var built = provider.GetRequiredService<IDataGatewayFactory>().Create((IGenericConfiguration)new MainDataGatewayConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "Main",
            Domain = "DataGateway",
            Implementation = "Main",
            IsEnabled = true,
            PrivilegedReadPermission = _permissionNamed,
        });
        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);

        _read = await built.ShouldHaveSucceeded().ShouldBeAssignableTo<IDataGateway>().ShouldNotBeNull()
            .Execute<IEnumerable<Dictionary<string, object?>>>(_query, new DataStoreTarget(Store, "dbo", Container), TestContext.Current.CancellationToken);
    }

    // No mapping has a transformation attached: the resolver reads the attachments and finds none.
    private FieldMappingTransformationResolver Transformations()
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
                _log.CreateLogger<TransformationConfigurationProvider>(), gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
    }
}
