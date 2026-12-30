using System;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Builders;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataNodes.Tests;

/// <summary>
/// A store a host declares in its <c>configurationSchema.json</c> states only its name and implementation, and is linked to its connection by that implementation
/// (FDW-8771): the builder builds it with no connection id, as every host's own stores are. A store configured at run time of a real type that states none is a
/// broken row and is refused. Neither is given an empty id.
/// </summary>
public sealed class HostDeclaredStoreConnectionTests
{
    private static DataStoreImplementationConfiguration Declaration() => new()
    {
        Id = Guid.NewGuid(),
        Name = "PlatformConfiguration",
        Implementation = "MsSql",
    };

    private static GenericDataStoreBuilder Configured(DataStoreImplementationConfiguration store)
    {
        var builder = new GenericDataStoreBuilder(FormatTypes.ByName("Json"));
        builder.Configure(store).IsSuccess.ShouldBeTrue();
        return builder;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8771")]
    public async Task AStoreAHostDeclaresIsBuiltWithNoConnectionIdAndNoInventedOne()
    {
        var builder = Configured(Declaration());
        builder.DeclareByHost();

        var built = await builder.Build(TestContext.Current.CancellationToken);

        built.HasSucceeded(out var dataStore).ShouldBeTrue(built.CurrentMessage);
        dataStore.ShouldNotBeNull().DeclaredByHost.ShouldBeTrue();
        dataStore.ConnectionId.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8771")]
    public async Task AStoredStoreOfARealTypeThatStatesNoConnectionIsStillRefused()
    {
        var built = await Configured(Declaration()).Build(TestContext.Current.CancellationToken);

        built.IsFailure.ShouldBeTrue();
        built.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("DATA-61047");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8771")]
    public async Task AStoreThatStatesAConnectionIsBuiltOnIt()
    {
        var connectionId = Guid.NewGuid();
        var store = Declaration();
        store.ConnectionId = connectionId;

        var built = await Configured(store).Build(TestContext.Current.CancellationToken);

        built.HasSucceeded(out var dataStore).ShouldBeTrue(built.CurrentMessage);
        dataStore.ShouldNotBeNull().ConnectionId.ShouldBe(connectionId);
    }
}
