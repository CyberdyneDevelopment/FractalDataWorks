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
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// A workspace's description lives in the descriptions table and not in <c>workspace.WorkspaceConfiguration</c> (FDW-6208): the workspace provider describes the
/// workspace in the unit of its save, declares the description a read takes with the workspace and a list searches (FDW-8146), and removes it with the workspace;
/// the list and detail routes map the text. The writer and the query parts are stand-ins; <c>DescriptionServiceTests</c> and <c>DescriptionQueriesTests</c> cover what they do.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Category", "Descriptions")]
public sealed class WorkspaceDescriptionsTests
{
    private static readonly Guid Quakes = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Floods = Guid.Parse("00000000-0000-0000-0000-0000000000c2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private WorkspaceConfigurationProvider Provider()
        => new(
            NullLogger<WorkspaceConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "workspace", "Workspace",
            _writer.Object, _queries.Object);

    private static DataWorkspaceConfiguration Workspace(Guid id, string name, string? description = null)
        => new() { Id = id, Name = name, Implementation = "DataWorkspace", Description = description, OrganizationId = Guid.Parse("00000000-0000-0000-0000-0000000000e1") };

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteObserverTheListSearchAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<IWorkspaceImplementationConfiguration>>();
        var declared = provider.ShouldBeAssignableTo<IConfigurationOwnText<IWorkspaceImplementationConfiguration>>().ShouldNotBeNull();
        declared.DescriptionType.ShouldBe("Workspace");
        declared.SearchedFields.ShouldBe(["Name"]);
        declared.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<IWorkspaceImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheImplementationProviderDeclaresTheDisplayNameAndPurposeOfItsTableForTheListSearch()
    {
        var declared = new WorkspaceImplementationConfigurationProvider<DataWorkspaceConfiguration>(
                NullLogger<WorkspaceImplementationConfigurationProvider<DataWorkspaceConfiguration>>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "workspace",
                "DataWorkspaceConfiguration")
            .ShouldBeAssignableTo<IImplementationListSearch>().ShouldNotBeNull();

        declared.ContainerName.ShouldBe("DataWorkspaceConfiguration");
        declared.SearchedFields.ShouldBe(["DisplayName", "Purpose"]);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Where the earthquake data lives")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedWorkspaceIsDescribedUnderTheWorkspaceTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Workspace", "Text", Quakes, "Quakes", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Provider().Written(Workspace(Quakes, "Quakes", text), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Workspace", "Text", Quakes, "Quakes", "Where the earthquake data lives", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(Workspace(Quakes, "Quakes", "Where the earthquake data lives"), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    // A real provider over a store that holds one domain row, and the implementation read that answers its record: the read the base makes for one member by id.
    private WorkspaceConfigurationProvider Holding(DataWorkspaceConfiguration record)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<DomainConfiguration>>.Success(
                [new DomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Workspace", Implementation = "Held" }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var implementation = new Mock<IImplementationConfigurationProvider<IWorkspaceImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(record));
        var provider = new WorkspaceConfigurationProvider(
            NullLogger<WorkspaceConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "workspace", "Workspace", _writer.Object, _queries.Object);
        provider.Register("Held", implementation.Object).IsSuccess.ShouldBeTrue();
        return provider;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadOfOneWorkspaceByIdTakesItsOwnDescription()
    {
        var record = Workspace(Quakes, "Quakes");
        _queries
            .Setup(q => q.OwnTexts("Workspace", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string> { [record.Id] = "Where the earthquake data lives" }));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Description.ShouldBe("Where the earthquake data lives");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionReadFailsTheReadOfOneWorkspace()
    {
        var record = Workspace(Quakes, "Quakes");
        _queries
            .Setup(q => q.OwnTexts("Workspace", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingAWorkspaceRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Workspace", Quakes, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var removed = await Provider().RemoveReferences(Quakes, null!, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheListAndDetailRoutesCarryTheDescriptionTheProviderFilled()
    {
        var filled = Workspace(Quakes, "Quakes", "Where the earthquake data lives");
        var ownership = new WorkspaceOwnership(Guid.Parse("00000000-0000-0000-0000-0000000000f1"), null);

        WorkspaceResponseMapper.ToSummary(filled, ownership, NullLogger.Instance).Value.ShouldNotBeNull().Description.ShouldBe("Where the earthquake data lives");
        WorkspaceResponseMapper.ToDetail(filled, ownership, NullLogger.Instance).Value.ShouldNotBeNull().Description.ShouldBe("Where the earthquake data lives");
    }
}
