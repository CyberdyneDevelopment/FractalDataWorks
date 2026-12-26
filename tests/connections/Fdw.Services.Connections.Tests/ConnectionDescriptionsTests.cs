using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Http.Limits;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Connections.MsSql.Limits;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// A connection's description lives in the descriptions table and not on <c>conn.Connection</c> (FDW-6208): the provider describes the connection in the unit of its
/// save, declares the description a read takes with the connection and a list searches (FDW-8146), and removes it with the connection. Its domain row holds
/// the connection's environment, read onto the connection and searched (FDW-8168). The member is on
/// <see cref="IConnectionImplementationConfiguration"/>, so one provider serves every connection type. The writer and the query parts are strict stand-ins;
/// <c>DescriptionServiceTests</c> and <c>DescriptionQueriesTests</c> cover what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class ConnectionDescriptionsTests
{
    private static readonly Guid Warehouse = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private ConnectionConfigurationProvider Connections()
        => new(
            NullLogger<ConnectionConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "conn", "Connection",
            new Lazy<IConfigurationPlacement>(() => new UnavailablePlacement()), _writer.Object, _queries.Object, new UnavailableAppLinks(),
            new Lazy<IConnectionPurposeGate>(() => new PurposeGateDouble()));

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteObserverTheListSearchAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Connections();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<IConnectionImplementationConfiguration>>();
        var declared = provider.ShouldBeAssignableTo<IConfigurationOwnText<IConnectionImplementationConfiguration>>().ShouldNotBeNull();
        declared.DescriptionType.ShouldBe("Connection");
        declared.SearchedFields.ShouldBe(["Name", "Environment"]);
        declared.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<IConnectionImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheRecordsMappersHaveNoDescriptionSoNoReadSelectsTheColumnAndNoSaveWritesIt()
    {
        new MsSqlConnectionConfigurationPocoMapper().GetPropertyNames().ShouldNotContain("Description");
        new MsSqlConnectionLimitConfigurationPocoMapper().GetPropertyNames().ShouldNotContain("Description");
        new HttpConnectionLimitConfigurationPocoMapper().GetPropertyNames().ShouldNotContain("Description");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("The warehouse database the order loads read from.")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedConnectionIsDescribedUnderTheConnectionTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Connection", "Text", Warehouse, "warehouse", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Connections().Written(
            new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse", Description = text }, null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Connection", "Text", Warehouse, "warehouse", "Warehouse", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Connections().Written(
            new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse", Description = "Warehouse" }, null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    // A real provider over a store that holds one domain row, and the implementation read that answers its record: the read the base makes for one member by id.
    private ConnectionConfigurationProvider Holding(MsSqlConnectionConfiguration record, string? environment = null)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<ConnectionDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ConnectionDomainConfiguration>>.Success(
                [new ConnectionDomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Connection", Implementation = "Held", Environment = environment }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var implementation = new Mock<IImplementationConfigurationProvider<IConnectionImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(record));
        var provider = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "conn", "Connection", new Lazy<Fdw.Services.Configuration.IConfigurationPlacement>(() => new Fdw.Services.Configuration.UnavailablePlacement()), _writer.Object, _queries.Object, new Fdw.Services.Configuration.UnavailableAppLinks(), new Lazy<IConnectionPurposeGate>(() => new PurposeGateDouble().Serving("Records")));
        provider.Register("Held", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    // FDW-10801: a grant holds the connection's name, so a rename would take the purpose off the connection.
    [Theory]
    [InlineData("Records", false)]
    [InlineData("warehouse", true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AConnectionThatServesAPurposeKeepsItsName(string storedName, bool renamed)
        => (await Holding(new MsSqlConnectionConfiguration { Id = Warehouse, Name = storedName })
            .AdmitsRename(Warehouse, storedName, "archive", TestContext.Current.CancellationToken)).IsSuccess.ShouldBe(renamed);

    // FDW-8397: an evaluation or a tag cites a connection with Citation.Of("conn.Connection") and holds no foreign key, so the provider the citation check finds must state that container (the tag and evaluation kinds' tests assert the same string).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheConnectionProviderStatesTheContainerTheConnectionCitationsName()
    {
        var provider = Holding(new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse" });

        provider.Container.ShouldBe("conn.Connection");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfOneConnectionByIdTakesItsOwnDescription()
    {
        var record = new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse" };
        _queries
            .Setup(q => q.OwnTexts("Connection", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string> { [record.Id] = "The warehouse database" }));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Description.ShouldBe("The warehouse database");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfOneConnectionTakesTheEnvironmentItsDomainRowHolds()
    {
        var record = new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse" };
        _queries
            .Setup(q => q.OwnTexts("Connection", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));

        var read = await Holding(record, "staging").Get(record.Id, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Environment.ShouldBe("staging");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionReadFailsTheReadOfOneConnection()
    {
        var record = new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse" };
        _queries
            .Setup(q => q.OwnTexts("Connection", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task EachWritePassesTheCallersToken()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _writer.Setup(w => w.Describe("Connection", "Text", Warehouse, "warehouse", "Warehouse", It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());
        _writer.Setup(w => w.DeleteAbout("Connection", Warehouse, It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());

        await Connections().Written(new MsSqlConnectionConfiguration { Id = Warehouse, Name = "warehouse", Description = "Warehouse" }, null!, cancelled.Token);
        await Connections().RemoveReferences(Warehouse, null!, cancelled.Token);

        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingAConnectionRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Connection", Warehouse, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Connections().RemoveReferences(Warehouse, null!, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writer.VerifyAll();
    }
}
