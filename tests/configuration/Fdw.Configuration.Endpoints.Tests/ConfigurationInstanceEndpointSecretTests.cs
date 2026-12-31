using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Configuration.Endpoints.Tests;

/// <summary>
/// The configuration instance endpoints read the marked containers of the platform store and no other (FDW-10717), and the get endpoint
/// masks a value only when the owning configuration type declares its member <see cref="SecretValueAttribute"/>; a column whose name only
/// looks secret is not masked by its name (FDW-4644, FDW-3002).
/// </summary>
[Trait("Category", "Security")]
public sealed class ConfigurationInstanceEndpointSecretTests
{
    private static readonly Guid InstanceId = new("aaaaaaaa-0000-0000-0000-000000000001");

    /// <summary>An owning configuration type: Password is declared secret; ApiKey only looks secret.</summary>
    private sealed class SqlConfiguration
    {
        [SecretValue]
        public string? Password { get; set; }

        public string? ApiKey { get; set; }

        public string? Server { get; set; }
    }

    private sealed class GetEndpoint(IConfigurationGatewayProvider gateways, IConfigurationContainerLookup lookup)
        : GetConfigurationInstanceEndpointBase(gateways, lookup, NullLogger<GetConfigurationInstanceEndpointBase>.Instance);

    private sealed class DeclaredGetEndpoint(IConfigurationGatewayProvider gateways, IConfigurationContainerLookup lookup)
        : GetConfigurationInstanceEndpointBase(gateways, lookup, NullLogger<GetConfigurationInstanceEndpointBase>.Instance)
    {
        protected override Result<Type> ConfigurationTypeOf(IDataContainer container)
            => Result<Type>.Succeeded(typeof(SqlConfiguration));
    }

    private sealed class ListEndpoint(IConfigurationGatewayProvider gateways, IConfigurationContainerLookup lookup)
        : ListConfigurationInstancesEndpointBase(gateways, lookup, NullLogger<ListConfigurationInstancesEndpointBase>.Instance);

    private static IDataField Field(string name)
    {
        var field = new Mock<IDataField>();
        field.Setup(f => f.Name).Returns(name);
        return field.Object;
    }

    private static IContainerKey Key(KeyTypeBase type, string localField, IDataContainer? referenced = null, string? referencedField = null)
    {
        var keyField = new Mock<IContainerKeyField>();
        keyField.Setup(k => k.LocalField).Returns(Field(localField));
        keyField.Setup(k => k.ReferencedField).Returns(referencedField is null ? null : Field(referencedField));
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyType).Returns(type);
        key.Setup(k => k.KeyFields).Returns([keyField.Object]);
        key.Setup(k => k.ReferencedContainer).Returns(referenced);
        return key.Object;
    }

    private static IField Column(string name, IDataType type)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.ExplicitType).Returns(type);
        return field.Object;
    }

    // Every table of the configuration database has these columns.
    private static IField[] Columns() =>
    [
        Column("Id", DataTypes.Guid), Column("Name", DataTypes.String), Column("IsCurrent", DataTypes.Bool), Column("IsDeleted", DataTypes.Bool),
    ];

    private static IDataContainer Container(string name, params IContainerKey[] keys) => Container(name, marked: true, "PlatformConfiguration", Columns(), keys);

    private static IDataContainer Container(string name, bool marked, string store, IField[] columns, params IContainerKey[] keys)
    {
        var storeNode = new Mock<IDataStore>();
        storeNode.Setup(s => s.Name).Returns(store);
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Name).Returns("conn");
        path.Setup(p => p.Store).Returns(storeNode.Object);
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(columns);
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Parent).Returns(path.Object);
        container.Setup(c => c.Keys).Returns(keys);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(marked
            ? new Dictionary<string, object>(StringComparer.Ordinal) { [ConfigurationInstanceMark.MetadataKey] = true }
            : new Dictionary<string, object>(StringComparer.Ordinal));
        return container.Object;
    }

    // conn.Connection: a top-level configuration (RowId Physical, Id Logical).
    private static IDataContainer Connection() => Container("Connection", Key(new PhysicalKeyType(), "RowId"), Key(new LogicalKeyType(), "Id"));

    // conn.MsSqlConnectionProperty: Name/Value rows under one version of their connection body, by its Physical key.
    private static IDataContainer Property(IDataContainer owner, bool marked = false)
        => Container("MsSqlConnectionProperty", marked, "PlatformConfiguration", Columns(),
            Key(new PhysicalKeyType(), "RowId"),
            Key(new ForeignKeyType(), "MsSqlConnectionConfigurationRowId", owner, "RowId"));

    private static Mock<IConfigurationContainerLookup> Lookup(params IDataContainer[] containers)
    {
        var lookup = new Mock<IConfigurationContainerLookup>();
        lookup.Setup(l => l.ByCategory("conn")).Returns(Result<IReadOnlyList<IDataContainer>>.Succeeded(containers));
        lookup.Setup(l => l.All()).Returns(Result<IReadOnlyList<IDataContainer>>.Succeeded(containers));
        return lookup;
    }

    private static (Mock<IConfigurationGatewayProvider> Provider, Mock<IConfigurationGateway> Gateway) Gateways(params Dictionary<string, object?>[] rows)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(rows));
        var provider = new Mock<IConfigurationGatewayProvider>();
        provider.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return (provider, gateway);
    }

    private static Dictionary<string, object?> Row(string name) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["Id"] = InstanceId,
        ["Name"] = name,
        ["CreatedAt"] = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc),
        ["Server"] = "db1",
        ["Password"] = "p@ss",
        ["ApiKey"] = "key-123",
    };

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACategoryOfOnlyAKeyValueChildContainerIsRefusedAndNeverRead()
    {
        var (provider, gateway) = Gateways(Row("Password"));
        var endpoint = Factory.Create<GetEndpoint>(provider.Object, Lookup(Property(Connection())).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Password" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OnlyTheTopLevelContainerOfACategoryIsReadNeverItsKeyValueChild()
    {
        var (provider, gateway) = Gateways();
        var connection = Connection();
        var endpoint = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(connection, Property(connection)).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Password" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeclaredSecretMemberIsMasked()
    {
        var (provider, _) = Gateways(Row("Warehouse"));
        var endpoint = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Values["Password"].ShouldBe("********");
        endpoint.Response.Values["Server"].ShouldBe("db1");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AColumnWhoseNameOnlyLooksSecretIsNotMaskedByItsName()
    {
        var (provider, _) = Gateways(Row("Warehouse"));
        var endpoint = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        endpoint.Response.Values["ApiKey"].ShouldBe("key-123");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AContainerWithNoDeclaredConfigurationTypeReturnsNoneOfItsValues()
    {
        var (provider, gateway) = Gateways(Row("Warehouse"));
        var endpoint = Factory.Create<GetEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        // The row was found and read; the refusal (InstanceTypeNotDeclared, a configuration error) comes after, not a failed query.
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheListReadsTheMarkedContainersOnly()
    {
        var (provider, gateway) = Gateways();
        var connection = Connection();
        var endpoint = Factory.Create<ListEndpoint>(provider.Object, Lookup(
            connection, Property(connection), Container("Users", marked: false, "PlatformConfiguration", Columns()),
            Container("Host", marked: true, "ServerConfiguration", Columns())).Object);

        await endpoint.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(
            It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(
            It.IsAny<IDataCommand>(), It.Is<DataStoreTarget>(target => target.Container == "Connection"), It.IsAny<CancellationToken>()), Times.Once);
    }

    // FDW-6830: a cancelled read of an instance is neither a missing row (the loop does not go on to the next container) nor a plain
    // failure; the endpoint answers the HTTP cancel (499).
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnInstanceReadThatWasCancelledAnswersCancelled()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<Dictionary<string, object?>>>());
        var provider = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var endpoint = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Mock<IConfigurationGatewayProvider> Reads(params Result<IEnumerable<Dictionary<string, object?>>>[] reads)
    {
        var gateway = new Mock<IConfigurationGateway>();
        var remaining = new Queue<Result<IEnumerable<Dictionary<string, object?>>>>(reads);
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => remaining.Dequeue());
        var provider = new Mock<IConfigurationGatewayProvider>();
        provider.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return provider;
    }

    // UnstatedFailure's own code answers 500, as a route that caught an exception does; a code of the Dependency range shows the failure itself is answered.
    private static Result<IEnumerable<Dictionary<string, object?>>> Unreadable()
        => Failure.From(new GenericMessage(MessageSeverity.Error, "The table cannot be read.", "DATA-70001"));

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AListWhoseReadFailedAnswersThatFailure()
    {
        var endpoint = Factory.Create<ListEndpoint>(
            Reads(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([Row("Warehouse")]), Unreadable()).Object,
            Lookup(Connection(), Container("Unreadable")).Object);

        await endpoint.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnInstanceWhoseReadFailedAnswersThatFailureNotAMissingRow()
    {
        var endpoint = Factory.Create<DeclaredGetEndpoint>(Reads(Unreadable()).Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AListWhoseReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<ListEndpoint>(
            Reads(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<Dictionary<string, object?>>>()).Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACreationTimeIsAnsweredAsStoredAndNoneWhenNoneIsStored()
    {
        var withOffset = Row("With offset");
        withOffset["CreatedAt"] = new DateTimeOffset(2026, 11, 10, 6, 0, 0, TimeSpan.FromHours(-6));
        var withNull = Row("With null");
        withNull["CreatedAt"] = null;
        var withoutColumn = Row("Without column");
        withoutColumn.Remove("CreatedAt");
        var (provider, _) = Gateways(Row("Without offset"), withOffset, withNull, withoutColumn);
        var endpoint = Factory.Create<ListEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.ToDictionary(instance => instance.Name, instance => instance.CreatedAt, StringComparer.Ordinal).ShouldBe(
            new Dictionary<string, DateTime?>(StringComparer.Ordinal)
            {
                ["Without offset"] = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc),
                ["With offset"] = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc),
                ["With null"] = null,
                ["Without column"] = null,
            },
            ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnInstanceWithoutACreationTimeShowsNone()
    {
        var row = Row("Warehouse");
        row.Remove("CreatedAt");
        var (provider, _) = Gateways(row);
        var endpoint = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.CreatedAt.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACreationTimeThatIsNoDateIsRefused()
    {
        var row = Row("Warehouse");
        row["CreatedAt"] = "yesterday";
        var (provider, _) = Gateways(row);
        var endpoint = Factory.Create<ListEndpoint>(provider.Object, Lookup(Connection()).Object);

        await endpoint.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }

    /// <summary>The containers that cannot hold configuration instances.</summary>
    public static TheoryData<string> WrongDeclarations => ["child", "id is no Guid", "no id", "no name"];

    [Theory]
    [MemberData(nameof(WrongDeclarations))]
    [Trait("Priority", "P0")]
    public async Task AMarkOnAContainerThatCannotHoldInstancesIsRefusedAndNothingIsRead(string wrong)
    {
        var container = wrong switch
        {
            "child" => Property(Connection(), marked: true),
            "id is no Guid" => Container("Wrong", marked: true, "PlatformConfiguration", [Column("Id", DataTypes.String), Column("Name", DataTypes.String)]),
            "no id" => Container("Wrong", marked: true, "PlatformConfiguration", [Column("Name", DataTypes.String)]),
            _ => Container("Wrong", marked: true, "PlatformConfiguration", [Column("Id", DataTypes.Guid)]),
        };
        var (provider, gateway) = Gateways(Row("Warehouse"));
        var list = Factory.Create<ListEndpoint>(provider.Object, Lookup(container).Object);
        var get = Factory.Create<DeclaredGetEndpoint>(provider.Object, Lookup(container).Object);

        await list.HandleAsync(new ListConfigurationInstancesRequest { Category = "conn" }, TestContext.Current.CancellationToken);
        await get.HandleAsync(new GetConfigurationInstanceRequest { Category = "conn", Name = "Warehouse" }, TestContext.Current.CancellationToken);

        list.HttpContext.Response.StatusCode.ShouldBe(500);
        get.HttpContext.Response.StatusCode.ShouldBe(500);
        gateway.Verify(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(
            It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
