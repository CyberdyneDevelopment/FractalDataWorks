using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Apps.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What the routes over a tenant's apps ask, answer and record (FDW-9996).</summary>
public sealed class TenantAppEndpointTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly AppState Portal = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Portal", "data-portal", "Data Portal", true);

    private readonly List<AdministrativeChangeEntry> _recorded = [];
    private readonly Mock<IAppAccessProvider> _access = new(MockBehavior.Strict);

    private sealed class ListProbe(IAppAccessProvider access) : ListTenantAppsEndpointBase(access)
    {
        public string AskedPolicy => ReadPolicy;
    }

    private sealed class SetProbe(IAppAccessProvider access, IAdministrativeAudit audit) : SetTenantAppEndpointBase(NullLogger.Instance, access, audit)
    {
        public string AskedPolicy => WritePolicy;
    }

    private SetProbe Set(bool recorded = true)
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AdministrativeChangeEntry entry, CancellationToken _) => _recorded.Add(entry))
            .ReturnsAsync(recorded ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("the audit store is down")));
        return Factory.Create<SetProbe>(_access.Object, audit.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ListsTheAppsOfTheTenantInTheRoute()
    {
        _access.Setup(a => a.ForTenant(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<AppState>>.Success([Portal]));
        var endpoint = Factory.Create<ListProbe>(_access.Object);

        await endpoint.HandleAsync(new TenantAppsRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("tenants:read");
        var app = endpoint.Response.ShouldHaveSingleItem();
        app.Slug.ShouldBe("data-portal");
        app.Enabled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASwitchIsAnsweredAndRecordedAtThePlatformLevel()
    {
        _access.Setup(a => a.SetForTenant(Tenant, "data-portal", true, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<AppState>.Success(Portal));
        var endpoint = Set();

        await endpoint.HandleAsync(new SetTenantAppRequest { TenantId = Tenant, App = "data-portal", Enabled = true }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("tenants:write");
        var entry = _recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("AppEnabled");
        entry.ItemId.ShouldBe($"{Tenant}:Portal");
        entry.Level.Name.ShouldBe("Platform");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARequestThatDoesNotSayOnOrOffIsRefusedAndSwitchesNothing()
    {
        var endpoint = Set();

        await endpoint.HandleAsync(new SetTenantAppRequest { TenantId = Tenant, App = "data-portal" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
        _access.VerifyNoOtherCalls();
        _recorded.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARefusedSwitchIsNotRecorded()
    {
        _access.Setup(a => a.SetForTenant(Tenant, "data-portal", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<AppState>.Failure(new GenericMessage("the caller holds no such right")));
        var endpoint = Set();

        await endpoint.HandleAsync(new SetTenantAppRequest { TenantId = Tenant, App = "data-portal", Enabled = true }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBeGreaterThanOrEqualTo(400);
        _recorded.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASwitchThatCouldNotBeRecordedIsAnsweredAsAFailure()
    {
        _access.Setup(a => a.SetForTenant(Tenant, "data-portal", true, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<AppState>.Success(Portal));
        var endpoint = Set(recorded: false);

        await endpoint.HandleAsync(new SetTenantAppRequest { TenantId = Tenant, App = "data-portal", Enabled = true }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }
}
