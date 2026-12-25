using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints;
using Fdw.Services.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What the routes over the apps one thing is in ask and answer, whatever the thing's domain (FDW-10001).</summary>
public sealed class MemberAppEndpointTests
{
    private static readonly AppImplementationConfiguration Orders = new() { Id = Guid.Parse("00000000-0000-0000-0000-0000000000d1"), Name = "Orders" };
    private static readonly AppLinkRequest OrdersLink = new("Thing", Orders.Id, "Orders");
    private static readonly AppLink Portal = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Portal");

    private readonly Mock<IConfigurationAppLinks> _links = new(MockBehavior.Strict);

    // The id the store holds under the name; null when it holds none.
    private Guid? _stored = Orders.Id;

    /// <summary>A domain whose members can be put in apps; which contract its members have does not matter to the routes.</summary>
    public interface IThings : IDomainConfigurationProvider<IAppImplementationConfiguration>, IAppLinkedConfigurationProvider<IAppImplementationConfiguration>;

    private sealed class ListProbe(IThings things) : ListMemberAppsEndpointBase<IAppImplementationConfiguration>(NullLogger.Instance, things, things)
    {
        public string AskedPolicy => ReadPolicy;

        protected override string ResourceName => "things";
    }

    private sealed class SetProbe(IThings things) : SetMemberAppEndpointBase<IAppImplementationConfiguration>(NullLogger.Instance, things, things)
    {
        public string AskedPolicy => WritePolicy;

        protected override string ResourceName => "things";
    }

    private IThings Things(bool there = true)
    {
        var things = new Mock<IThings>();
        things.Setup(t => t.AppLinkKind).Returns("Thing");
        things.Setup(t => t.AppLinks).Returns(_links.Object);
        things.Setup(t => t.WriteHolding("Orders", It.IsAny<Func<Guid, string, ConfigurationWriteScope, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, Func<Guid, string, ConfigurationWriteScope, Task<IGenericResult>> write, CancellationToken _) =>
            {
                if (_stored is not { } id)
                    return GenericResult<Guid?>.Success(null);

                var written = await write(id, "Orders", null!);
                return written.IsSuccess ? GenericResult<Guid?>.Success(id) : written.ToNewResult<Guid?>();
            });
        things.Setup(t => t.Get("Orders", ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IAppImplementationConfiguration>.Success(there ? Orders : null!));
        _links.Setup(l => l.AppsOf(OrdersLink, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<System.Collections.Generic.IReadOnlyList<AppLink>>.Success([Portal]));
        return things.Object;
    }

    private async Task<SetProbe> Set(bool? enabled, bool there = true)
    {
        var endpoint = Factory.Create<SetProbe>(Things(there));
        await endpoint.HandleAsync(new SetMemberAppRequest { Name = "Orders", App = "data-portal", Enabled = enabled }, TestContext.Current.CancellationToken);
        return endpoint;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ListsTheAppsTheThingIsInForACallerWhoMayReadIt()
    {
        var endpoint = Factory.Create<ListProbe>(Things());

        await endpoint.HandleAsync(new MemberAppsRequest { Name = "Orders" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("things:read");
        endpoint.Response.ShouldHaveSingleItem().Name.ShouldBe("Portal");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EnabledPutsTheThingInTheAppAndAnswersTheAppsItIsIn()
    {
        _links.Setup(l => l.Attach(OrdersLink, "data-portal", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var endpoint = await Set(true);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.AskedPolicy.ShouldBe("things:write");
        endpoint.Response.ShouldHaveSingleItem().Id.ShouldBe(Portal.AppId);
        _links.Verify(l => l.Attach(OrdersLink, "data-portal", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // FDW-10293: the cached read still answers the thing that was deleted; the link is for the one the store holds under the name now.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingMadeAgainUnderItsNameIsTheOnePutInTheApp()
    {
        var made = new AppLinkRequest("Thing", Guid.Parse("00000000-0000-0000-0000-0000000000d2"), "Orders");
        _stored = made.Id;
        _links.Setup(l => l.Attach(made, "data-portal", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        var things = Things();
        _links.Setup(l => l.AppsOf(made, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<System.Collections.Generic.IReadOnlyList<AppLink>>.Success([Portal]));
        var endpoint = Factory.Create<SetProbe>(things);

        await endpoint.HandleAsync(new SetMemberAppRequest { Name = "Orders", App = "data-portal", Enabled = true }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.ShouldHaveSingleItem().Id.ShouldBe(Portal.AppId);
        _links.Verify(l => l.Attach(made, "data-portal", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingTheStoreNoLongerHoldsIsNotFoundAndChangesNothing()
    {
        _stored = null;

        (await Set(true)).HttpContext.Response.StatusCode.ShouldBe(404);

        _links.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task NotEnabledTakesTheThingOutOfTheApp()
    {
        _links.Setup(l => l.Detach(OrdersLink, "data-portal", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Set(false)).HttpContext.Response.StatusCode.ShouldBe(200);

        _links.Verify(l => l.Detach(OrdersLink, "data-portal", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARequestThatDoesNotSayInOrOutIsRefusedAndChangesNothing()
    {
        (await Set(null)).HttpContext.Response.StatusCode.ShouldBe(400);

        _links.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AThingTheCallerCannotSeeIsNotFoundAndChangesNothing()
    {
        (await Set(true, there: false)).HttpContext.Response.StatusCode.ShouldBe(404);

        _links.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARefusalOfTheAppIsPassedOn()
    {
        _links.Setup(l => l.Attach(OrdersLink, "data-portal", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Failure(new GenericMessage("the tenant does not have the app")));

        (await Set(true)).HttpContext.Response.StatusCode.ShouldNotBe(200);

        _links.Verify(l => l.AppsOf(It.IsAny<AppLinkRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
