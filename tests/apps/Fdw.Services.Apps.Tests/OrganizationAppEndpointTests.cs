using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What the routes over an organization's apps and over a person's own apps ask, answer and record (FDW-9997).</summary>
public sealed class OrganizationAppEndpointTests
{
    private static readonly Guid Finance = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly AppState Portal = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Portal", "data-portal", "Data Portal", false);

    private readonly List<AdministrativeChangeEntry> _recorded = [];
    private readonly Mock<IAppAccessProvider> _access = new(MockBehavior.Strict);

    private sealed class ListProbe(IAppAccessProvider access) : ListOrganizationAppsEndpointBase(access)
    {
        public string AskedPolicy => ReadPolicy;
    }

    private sealed class SetProbe(IAppAccessProvider access, IAdministrativeAudit audit) : SetOrganizationAppEndpointBase(NullLogger.Instance, access, audit)
    {
        public string AskedPolicy => WritePolicy;
    }

    private sealed class MineProbe(IAppAccessProvider access) : ListMyAppsEndpointBase(access);

    private SetProbe Set()
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AdministrativeChangeEntry entry, CancellationToken _) => _recorded.Add(entry))
            .ReturnsAsync(GenericResult.Success());
        return Factory.Create<SetProbe>(_access.Object, audit.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ListsTheAppsOfTheOrganizationInTheRoute()
    {
        _access.Setup(a => a.ForOrganization(Finance, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<AppState>>.Success([Portal]));
        var endpoint = Factory.Create<ListProbe>(_access.Object);

        await endpoint.HandleAsync(new OrganizationAppsRequest { OrganizationId = Finance }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("organizations:read");
        endpoint.Response.ShouldHaveSingleItem().Enabled.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASwitchIsRecordedAtTheOrganizationLevelForTheOrganization()
    {
        _access.Setup(a => a.SetForOrganization(Finance, "data-portal", false, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<AppState>.Success(Portal));
        var endpoint = Set();

        await endpoint.HandleAsync(new SetOrganizationAppRequest { OrganizationId = Finance, App = "data-portal", Enabled = false }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("organizations:write");
        var entry = _recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe("AppDisabled");
        entry.Level.Name.ShouldBe("Organization");
        entry.OrganizationId.ShouldBe(Finance);
        entry.ItemId.ShouldBe($"{Finance}:Portal");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARequestThatDoesNotSayOnOrOffIsRefusedAndSwitchesNothing()
    {
        var endpoint = Set();

        await endpoint.HandleAsync(new SetOrganizationAppRequest { OrganizationId = Finance, App = "data-portal" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
        _access.VerifyNoOtherCalls();
        _recorded.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonReadsTheirOwnApps()
    {
        _access.Setup(a => a.ForCaller(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<IAppImplementationConfiguration>>.Success(
        [
            new AppImplementationConfiguration
            {
                Id = Portal.Id,
                Name = Portal.Name,
                Slug = Portal.Slug,
                DisplayName = Portal.DisplayName,
                Services = [new AppServiceConfiguration { ServiceName = "Pipeline", Ordinal = 1 }, new AppServiceConfiguration { ServiceName = "DataSet", Ordinal = 0 }],
            },
        ]));
        var endpoint = Factory.Create<MineProbe>(_access.Object);

        await endpoint.HandleAsync(TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.ShouldHaveSingleItem().Slug.ShouldBe("data-portal");
        endpoint.Response[0].Services.ShouldBe(["DataSet", "Pipeline"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoseAppsCannotBeReadIsAnsweredFromTheFailure()
    {
        _access.Setup(a => a.ForCaller(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IAppImplementationConfiguration>>.Failure(new GenericMessage("nobody is signed in to a tenant")));
        var endpoint = Factory.Create<MineProbe>(_access.Object);

        await endpoint.HandleAsync(TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBeGreaterThanOrEqualTo(400);
    }
}
