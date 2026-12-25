using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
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
    private readonly Mock<IDataGatewayTransaction> _unit = new();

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
        _gateway.Setup(g => g.BeginTransaction("PlatformConfiguration", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(_unit.Object));
        _unit.Setup(u => u.Execute<IEnumerable<TenantAppRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => _gateway.Object.Execute<IEnumerable<TenantAppRow>>(command, target, token));
        _unit.Setup(u => u.Execute<IEnumerable<AppResourceRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => _gateway.Object.Execute<IEnumerable<AppResourceRow>>(command, target, token));
        _unit.Setup(u => u.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));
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

    // The writes made: the links put in through a unit, and those taken out.
    private void Writes(int times)
        => (_gateway.Invocations.Count(made => Answers(made, typeof(int))) + _unit.Invocations.Count(made => Answers(made, typeof(ConfigurationWriteResult)))).ShouldBe(times);

    private static bool Answers(IInvocation made, Type answer)
        => made.Method.IsGenericMethod && made.Method.GetGenericArguments()[0] == answer;

    private async Task<IGenericResult> Attach(AppLinks links, string app)
    {
        var begun = await ConfigurationWriteScope.Begin(_gateway.Object, "PlatformConfiguration", NullLogger.Instance, TestContext.Current.CancellationToken);
        await using var unit = begun.Value.ShouldNotBeNull();
        return await links.Attach(Orders, app, unit, TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingIsPutInAnAppTheTenantHas()
    {
        (await Attach(Links(Tenant, [Portal.Id]), "Portal")).IsSuccess.ShouldBeTrue();

        Writes(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAppTheTenantDoesNotHaveIsRefused()
    {
        var refused = await Attach(Links(Tenant, []), "Portal");

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("does not have the app");
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAppThatIsNotThereIsRefused()
    {
        var links = Links(Tenant, [Portal.Id]);

        (await Attach(links, "Nowhere")).CurrentMessage.ShouldNotBeNull().ShouldContain("no app 'Nowhere'");
        (await links.Detach(Orders, "Nowhere", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.MembersOf(Orders.Kind, "Nowhere", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWhoActsInNoTenantIsRefused()
    {
        var links = Links(null, [Portal.Id], Portal.Id);

        (await Attach(links, "Portal")).IsFailure.ShouldBeTrue();
        (await links.Detach(Orders, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.AppsOf(Orders, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await links.MembersOf(Orders.Kind, "Portal", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task WhatIsAlreadySoWritesNothing()
    {
        (await Attach(Links(Tenant, [Portal.Id], Portal.Id), "Portal")).IsSuccess.ShouldBeTrue();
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
