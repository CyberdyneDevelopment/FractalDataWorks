using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-8859: a read that answers a None where a gate decides a write makes the gate fail. It answered a success, so the caller was told that a write
/// was made, or admitted, which nobody had decided.
/// </summary>
public sealed class OwnedItemGatesMissingReadTests
{
    private const string StoreName = "SharedFeeds";

    private static readonly Guid StoreId = Guid.Parse("0193f100-0000-7000-8000-0000000088a1");
    private static readonly Guid FeedId = Guid.Parse("0193f100-0000-7000-8000-0000000088a2");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReleaseWhoseStoresReadGaveNothingFailsAndChangesNothing()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        stores.Setup(s => s.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.NoValue());
        var gate = new DataStoreOwnedItemGate(
            stores.Object, new Mock<IDataStoreItemOwnership>(MockBehavior.Strict).Object, Audit(), Accessor(), NullLogger<DataStoreOwnedItemGate>.Instance);
        var changed = false;

        var released = await gate.Release(
            new WorkspaceConfiguration { Id = Guid.CreateVersion7(), Name = "VendorTeam", TenantId = Guid.CreateVersion7() },
            [
                new WorkspaceResourceConfiguration
                {
                    Id = Guid.CreateVersion7(), ResourceId = FeedId, ResourceType = DataContainerItemType.KindName, Relationship = "Owns", Name = "feed",
                },
            ],
            _ =>
            {
                changed = true;
                return Task.FromResult(Result.Succeeded());
            },
            TestContext.Current.CancellationToken);

        released.IsFailure.ShouldBeTrue();
        released.FailureReason().Code.ShouldBe(MissingValue.Code);
        changed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunWhoseOwnersReadGaveNothingIsNotAdmitted()
    {
        IDataStoreImplementationConfiguration store = new DataStoreImplementationConfiguration { Id = StoreId, Name = StoreName, Domain = "DataStore", Implementation = "MsSql" };
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        stores.Setup(s => s.Get(StoreName, It.IsAny<int>(), It.IsAny<ChildNarrowing>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        var ownership = new Mock<IDataStoreItemOwnership>(MockBehavior.Strict);
        ownership.Setup(o => o.Owners(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<DataStoreItemOwners>.NoValue());
        var writes = new DataStoreRunWrites(stores.Object, ownership.Object, Audit(), Accessor());

        var admitted = await writes.Admit(
            new Mock<IAuthenticationContext>().Object, "NightlyLoad", [new DataStoreRunTarget(StoreName, "vendor", "feed")], TestContext.Current.CancellationToken);

        admitted.IsFailure.ShouldBeTrue();
        admitted.FailureReason().Code.ShouldBe(MissingValue.Code);
    }

    // Strict, and with nothing set up: neither gate may record a write that it did not decide.
    private static DataStoreRecordedWriteAudit Audit() => new(new Mock<IAdministrativeAudit>(MockBehavior.Strict).Object, NullLogger<DataStoreRecordedWriteAudit>.Instance);

    private static IAuthenticationContextAccessor Accessor()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        return accessor.Object;
    }
}
