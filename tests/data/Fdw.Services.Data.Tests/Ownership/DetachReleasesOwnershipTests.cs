using Fdw.Services.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.Ownership;

/// <summary>
/// FDW-7024: while a container's <c>Owns</c> row is current, a store administrator who is not a member of the owner is refused at the owner's scope;
/// once the row is detached, the same write is decided by the store's rule.
/// </summary>
public sealed class DetachReleasesOwnershipTests
{
    private static readonly Guid StoreId = Guid.Parse("0193d100-0000-7000-8000-000000000001");
    private static readonly Guid TenantId = Guid.Parse("0193d100-0000-7000-8000-0000000000aa");
    private static readonly Guid ContainerId = Guid.Parse("0193d100-0000-7000-8000-000000000020");
    private static readonly Guid PathId = Guid.Parse("0193d100-0000-7000-8000-000000000010");
    private static readonly Guid VendorTeamId = Guid.Parse("0193d100-0000-7000-8000-0000000000f1");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreAdministratorIsRefusedAtTheOwnersScopeOnlyWhileTheOwnsRowIsCurrent()
    {
        var rows = new InMemoryOwnsRows([new WorkspaceResourceOwner(Guid.CreateVersion7(), ContainerId, VendorTeamId)]);
        var ownership = Ownership(rows);
        var item = new DataStoreItemAddress("SharedFeeds", "vendor", "AcmeFeed");
        var ct = TestContext.Current.CancellationToken;

        var owned = await ownership.Owners(StoreId, ct);
        var whileOwned = await ownership.MayWrite(StoreId, item, owned.ShouldHaveSucceeded()!.Of(Path(), Path().Containers[0]), ct);

        await rows.Release(rows.Rows.Single(), ct);
        var released = await ownership.Owners(StoreId, ct);
        var afterDetach = await ownership.MayWrite(StoreId, item, released.ShouldHaveSucceeded()!.Of(Path(), Path().Containers[0]), ct);

        whileOwned.IsFailure.ShouldBeTrue();
        whileOwned.Messages.Select(m => m.Code).ShouldContain(code => code!.EndsWith("31763", StringComparison.Ordinal));
        afterDetach.IsSuccess.ShouldBeTrue(afterDetach.CurrentMessage);
    }

    private static DataPathConfiguration Path() => new()
    {
        Id = PathId,
        Name = "vendor",
        PathValue = "vendor",
        Containers = [new DataContainerConfiguration { Id = ContainerId, Name = "AcmeFeed" }],
    };

    // The store administrator: holds datastores:write and passes the cross-tenant check, but may not write VendorTeam.
    private static DataStoreItemOwnership Ownership(InMemoryOwnsRows rows)
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        stores.Setup(s => s.TenantOf(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(TenantId));
        stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        var vendorTeam = new WorkspaceConfiguration { Id = VendorTeamId, Name = "VendorTeam", OrganizationId = Guid.CreateVersion7(), TenantId = TenantId };
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaces.Setup(w => w.Get(VendorTeamId, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(vendorTeam));

        workspaces.HoldsWorkspaces(vendorTeam);

        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.ManagesAsMember(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataStore", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(false));
        access.Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataStore", It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration w, string _, CancellationToken _) =>
                Failure.From(DataStoreItemOwnershipLog<DetachReleasesOwnershipTests>.WorkspaceNotFound(NullLogger<DetachReleasesOwnershipTests>.Instance, w.Name)));

        var caller = new Mock<IAuthenticationContext>(MockBehavior.Strict);
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.UserId).Returns("store-administrator");
        caller.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>());
        var accessor = new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict);
        accessor.SetupProperty(a => a.Current, caller.Object);

        var authorization = new Mock<IFrameworkAuthorizationService>(MockBehavior.Strict);
        authorization.Setup(a => a.Authorize(It.IsAny<IAuthenticationContext>(), "datastores", "write", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(true));

        return new DataStoreItemOwnership(
            stores.Object, workspaces.Object, access.Object, rows, authorization.Object, accessor.Object, OwnershipDoubles.Organizations(),
            new Mock<IAdministrativeAudit>(MockBehavior.Strict).Object, new Mock<IInheritedSettings>(MockBehavior.Strict).Object, NullLogger<DataStoreItemOwnership>.Instance);
    }

    // The Owns rows, held in memory: a release retires the row, so the next read no longer sees it, as the retire by Id does on the table.
    private sealed class InMemoryOwnsRows(List<WorkspaceResourceOwner> rows) : IWorkspaceResourceOwners
    {
        public List<WorkspaceResourceOwner> Rows { get; } = rows;

        public Task<Result<IReadOnlyList<WorkspaceResourceOwner>>> Owners(string kind, Guid resourceId, Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<IReadOnlyList<WorkspaceResourceOwner>>>(
                Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded([.. Rows.Where(row => row.ResourceId == resourceId)]));

        public Task<Result<IReadOnlyList<WorkspaceResourceOwner>>> Owned(string kind, Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<IReadOnlyList<WorkspaceResourceOwner>>>(
                Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(
                    string.Equals(kind, DataContainerItemType.KindName, StringComparison.Ordinal) ? [.. Rows] : []));

        public Task<Result<WorkspaceResourceConfiguration>> Own(
            IWorkspaceImplementationConfiguration workspace, string kind, Guid resourceId, string label, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("This test records no new owner.");

        public Task<Result> Release(WorkspaceResourceOwner owner, CancellationToken cancellationToken = default)
        {
            Rows.Remove(owner);
            return Task.FromResult(Result.Succeeded());
        }

        public Task<Result<IReadOnlyList<WorkspaceResourceConfiguration>>> ReleaseOnArchive(
            IWorkspaceImplementationConfiguration workspace, ConfigurationWriteScope unit, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("This test archives nothing.");
    }
}
