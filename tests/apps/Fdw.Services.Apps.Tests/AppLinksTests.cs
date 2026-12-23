using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What putting a thing in an app refuses, and what it leaves alone (FDW-10000). What is stored is read back on a real SQL Server in RealMsSqlAppLinksTests.</summary>
public sealed class AppLinksTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly AppImplementationConfiguration Portal = App("Portal", "data-portal");
    private static readonly AppImplementationConfiguration Audit = App("Audit", "audit");
    private static readonly AppLinkRequest Orders = new("DataSet", Guid.Parse("00000000-0000-0000-0000-0000000000d1"), "Orders");

    private readonly Mock<IConfigurationGateway> _gateway = new();

    private static AppImplementationConfiguration App(string name, string slug)
        => new() { Id = Guid.CreateVersion7(), Name = name, Slug = slug, DisplayName = $"The {name}", Domain = "App", Implementation = "DataPortal" };

    private AppLinks Links(Guid? tenant, Guid[] had, params Guid[] linked)
    {
        _gateway.Setup(g => g.Execute<IEnumerable<TenantAppRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<TenantAppRow>>.Success([.. had.Select(app => new TenantAppRow { Id = Guid.CreateVersion7(), TenantId = Tenant, AppId = app })]));
        _gateway.Setup(g => g.Execute<IEnumerable<AppResourceRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AppResourceRow>>.Success(
                [.. linked.Select(app => new AppResourceRow { Id = Guid.CreateVersion7(), TenantId = Tenant, AppId = app, ResourceType = Orders.Kind, ResourceId = Orders.Id })]));
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<int>.Success(1));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(_gateway.Object));

        var apps = new Mock<IAppConfigurationProvider>();
        apps.Setup(a => a.Get(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<IAppImplementationConfiguration>>.Success([Portal, Audit]));
        apps.Setup(a => a.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IAppImplementationConfiguration>.Success(null!));
        apps.Setup(a => a.Get("Portal", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IAppImplementationConfiguration>.Success(Portal));

        var person = new Mock<IAuthenticationContext>();
        person.Setup(p => p.IsAuthenticated).Returns(true);
        person.Setup(p => p.ActiveTenantId).Returns(tenant);
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.Setup(c => c.Current).Returns(person.Object);
        return new AppLinks(
            apps.Object, gateways.Object, new AppLinkTables("PlatformConfiguration", "app", "AppResource", "TenantApp"), caller.Object, NullLogger<AppLinks>.Instance);
    }

    private void Writes(int times)
        => _gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Exactly(times));

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingIsPutInAnAppTheTenantHas()
    {
        (await Links(Tenant, [Portal.Id]).Attach(Orders, "Portal", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        Writes(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAppTheTenantDoesNotHaveIsRefused()
    {
        var refused = await Links(Tenant, []).Attach(Orders, "Portal", TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("does not have the app");
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAppThatIsNotThereIsRefused()
    {
        var links = Links(Tenant, [Portal.Id]);

        (await links.Attach(Orders, "Nowhere", TestContext.Current.CancellationToken)).CurrentMessage.ShouldNotBeNull().ShouldContain("no app 'Nowhere'");
        (await links.Detach(Orders, "Nowhere", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.MembersOf(Orders.Kind, "Nowhere", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWhoActsInNoTenantIsRefused()
    {
        var links = Links(null, [Portal.Id], Portal.Id);

        (await links.Attach(Orders, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.Detach(Orders, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.AppsOf(Orders, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.MembersOf(Orders.Kind, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task WhatIsAlreadySoWritesNothing()
    {
        (await Links(Tenant, [Portal.Id], Portal.Id).Attach(Orders, "Portal", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await Links(Tenant, [Portal.Id]).Detach(Orders, "Portal", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeletedAppIsNotListed()
    {
        var listed = await Links(Tenant, [], Portal.Id, Guid.CreateVersion7(), Audit.Id).AppsOf(Orders, TestContext.Current.CancellationToken);

        listed.Value.ShouldNotBeNull().ShouldBe([new AppLink(Audit.Id, "Audit"), new AppLink(Portal.Id, "Portal")]);
    }
}
