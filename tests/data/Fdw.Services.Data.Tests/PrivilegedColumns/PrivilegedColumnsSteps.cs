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
    private IGenericResult<IEnumerable<Dictionary<string, object?>>>? _read;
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
    public void AskMetadata() => Returned(new QueryCommand<Dictionary<string, object?>> { IncludeMetadata = true });

    [When("a read asks for metadata, descriptions and keys")]
    public void AskAllButPrivileged()
        => Returned(new QueryCommand<Dictionary<string, object?>> { IncludeMetadata = true, IncludeDescriptions = true, IncludeKeys = true });

    [When("a read asks for the privileged columns")]
    public void AskPrivileged() => Returned(new QueryCommand<Dictionary<string, object?>> { IncludePrivileged = true });

    [When("the caller reads asking for the privileged columns through the gateway")]
    public Task ReadAskingPrivileged() => Read(new QueryCommand<Dictionary<string, object?>> { IncludePrivileged = true });

    [When("the caller reads asking for metadata through the gateway")]
    public Task ReadAskingMetadata() => Read(new QueryCommand<Dictionary<string, object?>> { IncludeMetadata = true });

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
        _read.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_read.CurrentMessage);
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
        => _returned = _schema.ShouldNotBeNull().GetReturnedFields(query.IncludeMetadata, query.IncludeDescriptions, query.IncludeKeys, query.IncludePrivileged);

    private async Task Read(QueryCommand<Dictionary<string, object?>> query)
    {
        _query = query;
        var host = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        var settings = FederationSettingsConfiguration.Read(host, NullLogger.Instance);
        settings.IsSuccess.ShouldBeTrue(settings.CurrentMessage);

        var container = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        container.Setup(c => c.Schema).Returns(_schema.ShouldNotBeNull());
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(s => s.Get(Store, "dbo", Container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataContainer>.Success(container.Object));

        var connection = new Mock<IDataConnection>();
        connection.Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback(() => _reached = true)
            .ReturnsAsync(GenericResult<IEnumerable<Dictionary<string, object?>>>.Success([]));
        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(c => c.Get(_connectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataConnection>.Success(connection.Object));

        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.Setup(s => s.ConnectionId).Returns(_connectionId);
        var storeProvider = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        storeProvider.Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(store.Object));

        var limits = new Mock<IConnectionLimitResolver>();
        limits.Setup(l => l.Resolve(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(GenericResult<IReadOnlyList<ConnectionLimitConfiguration>>.Success([]));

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
        services.AddSingleton(settings.Value.ShouldNotBeNull());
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

        _read = await built.Value.ShouldBeAssignableTo<IDataGateway>().ShouldNotBeNull()
            .Execute<IEnumerable<Dictionary<string, object?>>>(_query, new DataStoreTarget(Store, "dbo", Container), TestContext.Current.CancellationToken);
    }

    // No mapping has a transformation attached: the resolver reads the attachments and finds none.
    private FieldMappingTransformationResolver Transformations()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<FieldMappingTransformationConfiguration>>.Success([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                _log.CreateLogger<TransformationConfigurationProvider>(), gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries()));
    }
}
