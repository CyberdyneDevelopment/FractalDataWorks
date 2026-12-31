using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8121: a workspace's update and the writes made alongside it are one unit of work. The real workspace provider and the real release of owner
/// rows write into a store that keeps a write only when its unit commits, so what the store holds afterwards is what is asserted, not the answer alone.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceUpdateAlongsideTests
{
    private const string Store = "PlatformConfiguration";
    private const string WorkspaceRow = "WorkspaceConfiguration";
    private const string ResourceRow = "WorkspaceResource";
    private static readonly Guid Tenant = Guid.Parse("0193f200-0000-7000-8000-0000000000a1");
    private static readonly Guid WorkspaceId = Guid.Parse("0193f200-0000-7000-8000-0000000000f1");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AReleaseThatFailsAlongsideTheUpdateLeavesTheStoreWithNeitherTheUpdateNorAnyRelease()
    {
        var store = new UnitStore(WorkspaceId) { FailingRelease = 2 };

        var closed = await Close(store);

        closed.IsFailure.ShouldBeTrue();
        store.Made.ShouldBe([WorkspaceRow, ResourceRow]);
        store.Kept.ShouldBeEmpty();
        store.RolledBack.ShouldBeTrue();
        store.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnUpdateAndItsReleasesThatSucceedAreKeptTogether()
    {
        var store = new UnitStore(WorkspaceId);

        var closed = await Close(store);

        closed.IsSuccess.ShouldBeTrue(closed.CurrentMessage);
        store.Kept.ShouldBe([WorkspaceRow, ResourceRow, ResourceRow]);
        store.Committed.ShouldBeTrue();
        store.RolledBack.ShouldBeFalse();
    }

    // A workspace that owns a path and a container is updated, with the release of what it owns made alongside. The implementation provider stands in:
    // its write of the workspace's own row is one write into the unit it is given.
    private static async Task<Result> Close(UnitStore store)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([WorkspaceStore()]);
        gateway.Setup(g => g.BeginTransaction(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(store));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(Store)).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        var implementation = new Mock<IConfigurationWriteParticipant<IWorkspaceImplementationConfiguration>>();
        // The stand-in states the configuration type the real implementation provider saves, so the domain's attach check walks it (FDW-8314).
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(WorkspaceConfiguration));
        implementation.Setup(p => p.Save(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope unit, CancellationToken token) =>
                unit.Write(
                    new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [record.Id], markDeleted: false),
                    new DataStoreTarget(Store, "workspace", WorkspaceRow), token));

        var provider = new WorkspaceConfigurationProvider(
            NullLogger<WorkspaceConfigurationProvider>.Instance, gateways.Object, Store, "workspace", "Workspace", writer.Object, Mock.Of<IDescriptionQueries>());
        provider.Register(WorkspaceConfigurationProvider.ImplementationName, implementation.Object).IsSuccess.ShouldBeTrue();
        var owners = new WorkspaceResourceOwners(
            gateways.Object, provider, Mock.Of<IAuthenticationContextAccessor>(), Store, "workspace", NullLogger<WorkspaceResourceOwners>.Instance);

        var workspace = new WorkspaceConfiguration
        {
            Id = WorkspaceId, TenantId = Tenant, Name = "VendorTeam", Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName, Status = "Archived",
            Resources = [Owns("DataPath"), Owns("DataContainer")],
        };

        return await provider.UpdateAlongside(
            workspace, workspace.Domain, workspace.Implementation, workspace.Name,
            async (unit, token) => (await owners.ReleaseOnArchive(workspace, unit, token)).WithoutValue(), TestContext.Current.CancellationToken);
    }

    private static WorkspaceResourceConfiguration Owns(string kind) => new()
    {
        Id = Guid.CreateVersion7(), Name = kind, ResourceType = kind, ResourceId = Guid.CreateVersion7(), Relationship = "Owns",
    };

    private static IDataStore WorkspaceStore()
    {
        var domain = new Mock<IDataContainer>();
        domain.SetupGet(c => c.Name).Returns("Workspace");
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("Workspace")).Returns(Result<IDataContainer>.Succeeded(domain.Object));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path("workspace")).Returns(Result<IDataNodePath>.Succeeded(path.Object));
        return store.Object;
    }

    // A store with a unit of work: it answers the reads of the workspace's domain row, holds each write apart until the unit commits and drops them
    // when it is rolled back.
    private sealed class UnitStore(Guid workspaceId) : IDataGatewayTransaction
    {
        private readonly List<string> _pending = [];
        private int _releases;

        /// <summary>Gets which release of an owner row the store refuses, counted from one; zero refuses none.</summary>
        public int FailingRelease { get; init; }

        /// <summary>Gets the containers of the writes the store took into the unit.</summary>
        public List<string> Made { get; } = [];

        /// <summary>Gets the containers of the writes the store holds after the unit ended.</summary>
        public List<string> Kept { get; } = [];

        public bool Committed { get; private set; }

        public bool RolledBack { get; private set; }

        public bool IsActive => !Committed && !RolledBack;

        public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(IEnumerable<WorkspaceDomainConfiguration>))
                return Answer<T>(new[] { new WorkspaceDomainConfiguration { Id = workspaceId, TenantId = Tenant, Name = "VendorTeam", Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName } });

            if (typeof(T) == typeof(IEnumerable<Dictionary<string, object?>>))
                return Answer<T>(new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 7, ["Id"] = workspaceId } });

            if (string.Equals(target.Container, ResourceRow, StringComparison.Ordinal) && ++_releases == FailingRelease)
                return Task.FromResult<Result<T>>(Failure.From(new GenericMessage("The store refused the release.")));

            Made.Add(target.Container);
            _pending.Add(target.Container);
            return Answer<T>(new ConfigurationWriteResult([], null));
        }

        public Task<Result> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The update makes no write without a result.");

        public Task<Result> Commit(CancellationToken cancellationToken = default)
        {
            Committed = true;
            Kept.AddRange(_pending);
            _pending.Clear();
            return Task.FromResult(Result.Succeeded());
        }

        public Task<Result> Rollback(CancellationToken cancellationToken = default)
        {
            RolledBack = true;
            _pending.Clear();
            return Task.FromResult(Result.Succeeded());
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static Task<Result<T>> Answer<T>(object answer) =>
            Task.FromResult<Result<T>>(Result<T>.Succeeded((T)answer));
    }
}
