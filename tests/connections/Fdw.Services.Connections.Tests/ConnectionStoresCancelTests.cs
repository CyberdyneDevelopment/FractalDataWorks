using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-7025: a cancel the grant or assignment store answers to the connection stores comes back from their public methods as that cancel: not a failure of the read
/// or the write that was asked for, and not a success.
/// </summary>
public sealed class ConnectionStoresCancelTests
{
    private static readonly Guid Organization = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000004");

    private static Result<T> Cancel<T>() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static Mock<IConnectionGrantConfigurationProvider> GrantsThatCancel()
    {
        var grants = new Mock<IConnectionGrantConfigurationProvider>(MockBehavior.Strict);
        grants.Setup(g => g.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IReadOnlyList<IConnectionGrantImplementationConfiguration>>());
        grants.Setup(g => g.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IConnectionGrantImplementationConfiguration>());
        return grants;
    }

    private static Mock<IConnectionAssignmentConfigurationProvider> AssignmentsThatCancel()
    {
        var assignments = new Mock<IConnectionAssignmentConfigurationProvider>(MockBehavior.Strict);
        assignments.Setup(a => a.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IReadOnlyList<IConnectionAssignmentImplementationConfiguration>>());
        assignments
            .Setup(a => a.Find(It.IsAny<Func<ConnectionAssignmentImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancel<IReadOnlyList<ConnectionAssignmentImplementationConfiguration>>());
        return assignments;
    }

    private static ConnectionGrants GrantStore() =>
        new(GrantsThatCancel().Object, AssignmentsThatCancel().Object, new Mock<IAdministeredConnectionProvider>(MockBehavior.Strict).Object,
            new Mock<ITenantProvider>(MockBehavior.Strict).Object, NullLogger<ConnectionGrants>.Instance);

    private static ConnectionAssignments AssignmentStore()
    {
        var scope = new Mock<IOrganizationScope>(MockBehavior.Strict);
        scope.Setup(s => s.TenantOf(It.IsAny<string>(), Organization, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        return new ConnectionAssignments(scope.Object, AssignmentsThatCancel().Object, GrantsThatCancel().Object, NullLogger<ConnectionAssignments>.Instance);
    }

    [Fact]
    public async Task GrantListPassesUpACancelledRead() =>
        ShouldBeTheCancel((await GrantStore().List(Tenant, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task GrantRevokePassesUpACancelledRead() =>
        ShouldBeTheCancel((await GrantStore().Revoke(Tenant, "files", "Documents", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task AssignmentListPassesUpACancelledRead() =>
        ShouldBeTheCancel((await AssignmentStore().List(Organization, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task AssignmentUnassignPassesUpACancelledRead() =>
        ShouldBeTheCancel((await AssignmentStore().Unassign(Organization, "Documents", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task AssignmentAssignPassesUpACancelledGrantRead() =>
        ShouldBeTheCancel((await AssignmentStore().Assign(Organization, "Documents", Guid.NewGuid(), null, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task DocumentStoresForPassesUpACancelledAssignmentRead()
    {
        var stores = new DocumentStores(
            AssignmentsThatCancel().Object, GrantsThatCancel().Object, new Mock<IDocumentConnectionProvider>(MockBehavior.Strict).Object, null,
            NullLogger<DocumentStores>.Instance);

        ShouldBeTheCancel((await stores.For(Organization, "Documents", TestContext.Current.CancellationToken)).WithoutValue());
    }

    [Fact]
    public async Task GrantPassesUpACancelledTenantRead()
    {
        var tenants = new Mock<ITenantProvider>(MockBehavior.Strict);
        tenants.Setup(t => t.Get(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<ITenant>());
        var grants = new ConnectionGrants(
            GrantsThatCancel().Object, AssignmentsThatCancel().Object, new Mock<IAdministeredConnectionProvider>(MockBehavior.Strict).Object, tenants.Object,
            NullLogger<ConnectionGrants>.Instance);

        ShouldBeTheCancel((await grants.Grant(Tenant, "files", "Documents", "files", false, TestContext.Current.CancellationToken)).WithoutValue());
    }

    [Fact]
    public async Task DocumentRecordStoresForPassesUpACancelledAssignmentRead()
    {
        var stores = new DocumentRecordStores(
            AssignmentsThatCancel().Object, GrantsThatCancel().Object, new Mock<IDocumentRecordConnectionProvider>(MockBehavior.Strict).Object, null,
            NullLogger<DocumentRecordStores>.Instance);

        ShouldBeTheCancel((await stores.For(Organization, TestContext.Current.CancellationToken)).WithoutValue());
    }
}
