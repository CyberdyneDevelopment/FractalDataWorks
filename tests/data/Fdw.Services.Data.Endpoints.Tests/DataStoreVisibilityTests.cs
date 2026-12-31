using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// A data store is narrowed to organizations of its own tenant: a request that names none narrows nothing, one that names an organization that is not there or is
/// another tenant's is refused before any group is made, and the store's own organizations become the group the store carries.
/// </summary>
public sealed class DataStoreVisibilityTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Billing = Guid.CreateVersion7();
    private static readonly Guid Elsewhere = Guid.CreateVersion7();
    private static readonly Guid Group = Guid.CreateVersion7();

    private static Mock<IOrganizationConfigurationProvider> Organizations()
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(o => o.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationImplementationConfiguration>>.Succeeded(
                [Organization(Billing, Tenant), Organization(Elsewhere, Guid.CreateVersion7())]));
        return organizations;
    }

    private static IOrganizationImplementationConfiguration Organization(Guid id, Guid tenant)
    {
        var organization = new Mock<IOrganizationImplementationConfiguration>();
        organization.SetupGet(o => o.Id).Returns(id);
        organization.SetupGet(o => o.TenantId).Returns(tenant);
        return organization.Object;
    }

    private static Mock<IDataStoreConfigurationProvider> Stores()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores
            .Setup(s => s.VisibilityGroupOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid?>.Succeeded(Group));
        return stores;
    }

    [Fact]
    public async Task NoOrganizationsNarrowNothing()
    {
        var stores = Stores();

        var group = await DataStoreVisibility.GroupFor(stores.Object, Organizations().Object, "LogDb", Tenant, [], NullLogger<DataStoreVisibilityTests>.Instance, CancellationToken.None);

        group.IsNone.ShouldBeTrue(group.CurrentMessage);
        stores.Verify(s => s.VisibilityGroupOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheStoresOwnOrganizationsBecomeItsGroup()
    {
        var group = await DataStoreVisibility.GroupFor(Stores().Object, Organizations().Object, "LogDb", Tenant, [Billing], NullLogger<DataStoreVisibilityTests>.Instance, CancellationToken.None);

        group.HasSucceeded(out var made).ShouldBeTrue(group.CurrentMessage);
        made.ShouldBe(Group);
    }

    [Fact]
    public async Task AnOrganizationOfAnotherTenantIsRefused()
    {
        var stores = Stores();

        var group = await DataStoreVisibility.GroupFor(stores.Object, Organizations().Object, "LogDb", Tenant, [Billing, Elsewhere], NullLogger<DataStoreVisibilityTests>.Instance, CancellationToken.None);

        group.IsFailure.ShouldBeTrue();
        stores.Verify(s => s.VisibilityGroupOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnOrganizationThatIsNotThereIsRefused()
    {
        var group = await DataStoreVisibility.GroupFor(Stores().Object, Organizations().Object, "LogDb", Tenant, [Guid.CreateVersion7()], NullLogger<DataStoreVisibilityTests>.Instance, CancellationToken.None);

        group.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task NoTenantInForceHasNoOrganizations()
    {
        var group = await DataStoreVisibility.GroupFor(Stores().Object, Organizations().Object, "LogDb", null, [Billing], NullLogger<DataStoreVisibilityTests>.Instance, CancellationToken.None);

        group.IsFailure.ShouldBeTrue();
    }
}
