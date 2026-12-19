using System;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Abstractions.Tests;

/// <summary>
/// FDW-9319: a connection type with no session context keeps one cache partition for its callers, and the key of a cached
/// read states the data store by name, which two tenants may both hold. Two tenants reading the same query from a store of
/// one name were given one entry, so the second was given the first's rows. The partition carries the tenant of the caller.
/// </summary>
public sealed class NoSessionContextCachePartitionTests
{
    private static readonly Guid TenantA = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = new("22222222-2222-2222-2222-222222222222");

    private static IAuthenticationContext ActingIn(Guid? tenantId)
    {
        var context = new Mock<IAuthenticationContext>();
        context.Setup(c => c.ActiveTenantId).Returns(tenantId);
        return context.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TwoTenantsReadingFromOneStoreNameAreGivenTwoPartitions()
    {
        // The rest of a cached read's key (path, container, data store name, query hash, result type) does not depend on the caller,
        // so two tenants' reads of one query from a store of one name share an entry exactly when their partitions are equal.
        foreach (var option in NoSessionContextTypes.All())
            option.CachePartition(ActingIn(TenantA)).ShouldNotBe(option.CachePartition(ActingIn(TenantB)));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TwoCallersOfOneTenantShareOneEntry()
    {
        foreach (var option in NoSessionContextTypes.All())
            option.CachePartition(ActingIn(TenantA)).ShouldBe(option.CachePartition(ActingIn(TenantA)));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Caching")]
    public void AnEmptyAnswerIsKeptForEveryCaller()
    {
        foreach (var option in NoSessionContextTypes.All())
        {
            option.KeepsEmptyReads(ActingIn(TenantA)).ShouldBeTrue();
            option.KeepsEmptyReads(null).ShouldBeTrue();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ACallerInNoTenantHasAPartitionOfItsOwn()
    {
        foreach (var option in NoSessionContextTypes.All())
        {
            var none = option.CachePartition(ActingIn(null));
            none.ShouldNotBe(option.CachePartition(ActingIn(TenantA)));
            none.ShouldBe(option.CachePartition(null));
        }
    }
}
