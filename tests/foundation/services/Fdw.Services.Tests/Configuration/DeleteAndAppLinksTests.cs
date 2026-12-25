using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// The delete of a member takes it out of every app, in the unit that deletes it (FDW-10000). Its provider is not placed in workspaces, as the one of the connections is not.
/// </summary>
public sealed class DeleteAndAppLinksTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeletedMemberIsTakenOutOfItsAppsOnce()
    {
        var links = new NotedAppLinks(refuses: false);
        var (deleted, member, gateway) = await Deleted(new ServiceCollection().AddSingleton<IConfigurationAppLinks>(links));

        deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        gateway.Transaction.Committed.ShouldBeTrue();
        links.Released.ShouldHaveSingleItem().ShouldBe(new AppLinkRequest("TestKind", member.Id, member.Name));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeleteWhoseLinksCannotBeTakenAwayChangesNothing()
    {
        var (deleted, _, gateway) = await Deleted(new ServiceCollection().AddSingleton<IConfigurationAppLinks>(new NotedAppLinks(refuses: true)));

        deleted.IsFailure.ShouldBeTrue();
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AHostWithoutAppsDeletesAsBefore()
    {
        var (deleted, _, gateway) = await Deleted(new ServiceCollection());

        deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AHostWithoutAppsRefusesToPutAThingInOne()
    {
        var links = ConfigurationAppLinksSource.From(new ServiceCollection().BuildServiceProvider());
        var orders = new AppLinkRequest("DataSet", Guid.CreateVersion7(), "Orders");

        var begun = await ConfigurationWriteScope.Begin(
            RecursiveCascadeSaveTests.StoredAggregate(RecursiveCascadeSaveTests.StoredMember()),
            "PlatformConfiguration", NullLogger.Instance, TestContext.Current.CancellationToken);
        await using var unit = begun.Value.ShouldNotBeNull();
        (await links.Attach(orders, "Portal", unit, TestContext.Current.CancellationToken)).CurrentMessage.ShouldNotBeNull().ShouldContain("this host has no apps");
        (await links.Detach(orders, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.MembersOf("DataSet", "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.InApp("DataSet", "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.AppsOf(orders, TestContext.Current.CancellationToken)).Value.ShouldNotBeNull().ShouldBeEmpty();
    }

    private static async Task<(IGenericResult Deleted, Fdw.Configuration.DomainConfiguration Member, RecursiveCascadeSaveTests.RecordingGateway Gateway)> Deleted(IServiceCollection services)
    {
        var member = RecursiveCascadeSaveTests.StoredMember();
        var gateway = RecursiveCascadeSaveTests.StoredAggregate(member);
        var domain = new AppLinkedDomainProvider(
            RecursiveCascadeSaveTests.GatewayProviderFor(gateway), ConfigurationAppLinksSource.From(services.BuildServiceProvider()));
        domain.Register("Default", RecursiveCascadeSaveTests.ImplementationProvider(gateway));
        return (await domain.Delete(member.Id, TestContext.Current.CancellationToken), member, gateway);
    }

    private sealed class AppLinkedDomainProvider(Fdw.Services.Data.Abstractions.IConfigurationGatewayProvider gatewayProvider, IConfigurationAppLinks appLinks)
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>(
              NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance, gatewayProvider, "PlatformConfiguration", "pipe", "TestRootDomain"),
          IAppLinkedConfigurationProvider<ITestRootImplementationConfiguration>
    {
        public string AppLinkKind => "TestKind";

        public IConfigurationAppLinks AppLinks { get; } = appLinks;
    }

    // Notes each member it was asked to take out of its apps.
    private sealed class NotedAppLinks(bool refuses) : IConfigurationAppLinks
    {
        public List<AppLinkRequest> Released { get; } = [];

        public Task<IGenericResult> Release(AppLinkRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Released.Add(request);
            return Task.FromResult(refuses ? GenericResult.Failure(new GenericMessage("the links cannot be taken away")) : GenericResult.Success());
        }

        public Task<IGenericResult> Attach(AppLinkRequest request, string app, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IGenericResult> Detach(AppLinkRequest request, string app, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IReadOnlyList<AppLink>>> AppsOf(AppLinkRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IReadOnlyList<Guid>>> MembersOf(string kind, string app, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IFilterNode>> InApp(string kind, string app, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
