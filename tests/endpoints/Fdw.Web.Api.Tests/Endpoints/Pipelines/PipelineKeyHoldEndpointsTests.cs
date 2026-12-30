using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// Tests for the routes of the hold on a key (FDW-6939, FDW-8012): <c>POST /pipeline-keys/hold</c> places it, <c>DELETE /pipeline-keys/hold?key=</c> releases it and <c>GET /pipeline-keys/holds</c> lists the holds that stand. The person is the signed-in caller and the tenant the caller's, never
/// from the body; a caller that is no person, or acts in no tenant, is refused before the service is asked; the service's own refusals (a key that is held, a key that is not held, no reason) are answered with
/// a client status. The permission is <c>pipelines:hold</c>, stated in <c>Configure</c>, so a deployment gives holding to other people than starting and cancelling.
/// </summary>
public sealed class PipelineKeyHoldEndpointsTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Person = Guid.Parse("55555555-0000-0000-0000-000000000005");

    private readonly Mock<IPipelineKeyHolds> _holds = new(MockBehavior.Strict);
    private readonly Mock<IAuthenticationContextAccessor> _authentication = new();
    private readonly Mock<IUserConfigurationProvider> _users = new(MockBehavior.Strict);
    private readonly Mock<IAuthorizationService> _authorization = new(MockBehavior.Strict);

    private void MayReadUsers(bool may) =>
        _authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), "users:read")).ReturnsAsync(may ? AuthorizationResult.Success() : AuthorizationResult.Failed());

    private void UsersRead(Result<IReadOnlyList<UserDomainConfiguration>> answered) =>
        _users.As<IDomainRecordProvider<UserDomainConfiguration>>()
            .Setup(u => u.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answered);

    private void UsersRead(params UserDomainConfiguration[] users) => UsersRead(Result<IReadOnlyList<UserDomainConfiguration>>.Succeeded(users));

    // The tenant is the one the caller's token states (ActiveTenantId), the way every host has it: the ETL host resolves no tenant per request, so there is no tenant context to stand in
    // for it here, and none is given to the endpoints (FDW-6977).
    private void Caller(string userId, bool authenticated = true, Guid? tenant = null)
    {
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.IsAuthenticated).Returns(authenticated);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.UserId).Returns(userId);
        context.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        _authentication.SetupGet(a => a.Current).Returns(context.Object);
    }

    private sealed class PlaceProbe(IPipelineKeyHolds holds, IAuthenticationContextAccessor authentication)
        : PlacePipelineKeyHoldEndpointBase(NullLogger<PlacePipelineKeyHoldEndpointBase>.Instance, holds, authentication);

    private sealed class ReleaseProbe(IPipelineKeyHolds holds, IAuthenticationContextAccessor authentication)
        : ReleasePipelineKeyHoldEndpointBase(NullLogger<ReleasePipelineKeyHoldEndpointBase>.Instance, holds, authentication);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task APersonInATenantPlacesAHoldWithTheirOwnIdAndTheTenantAndTheKeyAndReasonTheyState()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        var at = DateTimeOffset.Parse("2026-11-19T12:00:00+00:00");
        _holds.Setup(h => h.Place(Tenant, "chat-9", Person, "waiting for the answer", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineKeyHold>.Succeeded(new PipelineKeyHold(Person, at, "waiting for the answer")));
        var endpoint = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new PlacePipelineKeyHoldRequest { Key = "chat-9", Reason = "waiting for the answer" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        _holds.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACallerInThePlatformTenantHoldsAKeyOfThatTenantLikeAnyOther()
    {
        // FDW-6977: the seeded admin acts in the platform tenant (all F). It is a tenant like any other; the ETL host resolves no tenant per request, so the token's own claim is the only source.
        var platform = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
        Caller(Person.ToString("D"), tenant: platform);
        _holds.Setup(h => h.Place(platform, "chat-9", Person, "a reason", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineKeyHold>.Succeeded(new PipelineKeyHold(Person, DateTimeOffset.Parse("2026-11-19T12:00:00+00:00"), "a reason")));
        var endpoint = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new PlacePipelineKeyHoldRequest { Key = "chat-9", Reason = "a reason" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        _holds.VerifyAll();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    [InlineData("not-a-person-id", true)]
    [InlineData("55555555-0000-0000-0000-000000000005", false)]
    public async Task ACallerThatIsNoPersonIsRefusedAsUnauthenticatedBeforeTheServiceIsAsked(string userId, bool authenticated)
    {
        Caller(userId, authenticated, tenant: Tenant);
        var endpoint = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new PlacePipelineKeyHoldRequest { Key = "chat-9", Reason = "a reason" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(401);
        _holds.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACallerWhoseTokenStatesNoTenantIsRefusedBeforeTheServiceIsAsked()
    {
        Caller(Person.ToString("D"));
        var endpoint = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new PlacePipelineKeyHoldRequest { Key = "chat-9", Reason = "a reason" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
        _holds.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task APlaceOnAKeyThatIsHeldIsAnsweredWithAConflict()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        _holds.Setup(h => h.Place(Tenant, "chat-9", Person, "a reason", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(PipelineRunClaimLog<PipelineKeyHoldEndpointsTests>.KeyAlreadyHeld(NullLogger<PipelineKeyHoldEndpointsTests>.Instance, "chat-9", Guid.NewGuid(), "2026-11-19T12:00:00Z", "waiting")));
        var endpoint = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new PlacePipelineKeyHoldRequest { Key = "chat-9", Reason = "a reason" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(409);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AnyCallerWithThePermissionInTheTenantReleasesTheHoldAndTheRunsItPromotedAreAnswered()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        _holds.Setup(h => h.Release(Tenant, "chat-9", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineKeyHoldReleased>.Succeeded(new PipelineKeyHoldReleased(Guid.NewGuid(), [])));
        var endpoint = Factory.Create<ReleaseProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new ReleasePipelineKeyHoldRequest { Key = "chat-9" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        _holds.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AReleaseOfAKeyThatIsNotHeldIsAnsweredAsNotFound()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        _holds.Setup(h => h.Release(Tenant, "chat-9", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(PipelineRunClaimLog<PipelineKeyHoldEndpointsTests>.KeyNotHeld(NullLogger<PipelineKeyHoldEndpointsTests>.Instance, "chat-9")));
        var endpoint = Factory.Create<ReleaseProbe>(_holds.Object, _authentication.Object);

        await endpoint.HandleAsync(new ReleasePipelineKeyHoldRequest { Key = "chat-9" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
    }

    private sealed class ListProbe(IPipelineKeyHolds holds, IAuthenticationContextAccessor authentication, IUserConfigurationProvider users, IAuthorizationService authorization)
        : ListPipelineKeyHoldsEndpointBase(NullLogger<ListPipelineKeyHoldsEndpointBase>.Instance, holds, authentication, users, authorization);

    private async Task<ListProbe> ListOneHold()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        _holds.Setup(h => h.List(Tenant, 0, 25, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineKeyHoldPage>.Succeeded(new PipelineKeyHoldPage(
                [new PipelineKeyStandingHold("chat-9", Person, DateTimeOffset.Parse("2026-11-26T12:00:00+00:00"), "waiting")], 1)));
        var endpoint = Factory.Create<ListProbe>(Paged(25, 100), _holds.Object, _authentication.Object, _users.Object, _authorization.Object);
        await endpoint.HandleAsync(new ListPipelineKeyHoldsRequest { Page = 1 }, TestContext.Current.CancellationToken);
        return endpoint;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWhoMayNotReadUsersIsToldSoAndNoUserIsRead()
    {
        MayReadUsers(false);

        var endpoint = await ListOneHold();

        var hold = endpoint.Response.Items.ShouldHaveSingleItem();
        hold.HeldByName.ShouldBeNull();
        hold.HeldByNameState.ShouldBe("NotPermitted");
        hold.HeldBy.ShouldBe(Person);
        _users.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AHolderTheCallerIsNotShownIsNotVisibleAndTheIdIsNotPutWhereTheNameBelongs()
    {
        MayReadUsers(true);
        UsersRead();

        var endpoint = await ListOneHold();

        var hold = endpoint.Response.Items.ShouldHaveSingleItem();
        hold.HeldByName.ShouldBeNull();
        hold.HeldByNameState.ShouldBe("NotVisible");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task UsersThatCannotBeReadRefuseTheList()
    {
        MayReadUsers(true);
        UsersRead(Failure.From(PipelineRunClaimLog<PipelineKeyHoldEndpointsTests>.HoldsNotRead(NullLogger<PipelineKeyHoldEndpointsTests>.Instance, "the users are away")));

        var endpoint = await ListOneHold();

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }

    // The page sizes come from the settings, as every list's do.
    private static Action<DefaultHttpContext> Paged(int defaultSize, int maxSize) => context =>
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.DefaultPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(defaultSize)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(maxSize)));
        context.AddTestServices(s => s.AddSingleton(settings.Object));
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACallerInATenantReadsAPageOfThatTenantsHolds()
    {
        Caller(Person.ToString("D"), tenant: Tenant);
        var at = DateTimeOffset.Parse("2026-11-26T12:00:00+00:00");
        MayReadUsers(true);
        UsersRead(new UserDomainConfiguration { Id = Person, Name = "pat" });
        _holds.Setup(h => h.List(Tenant, 25, 25, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineKeyHoldPage>.Succeeded(new PipelineKeyHoldPage([new PipelineKeyStandingHold("chat-9", Person, at, "waiting")], 26)));
        var endpoint = Factory.Create<ListProbe>(Paged(25, 100), _holds.Object, _authentication.Object, _users.Object, _authorization.Object);

        await endpoint.HandleAsync(new ListPipelineKeyHoldsRequest { Page = 2 }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Page.ShouldBe(2);
        endpoint.Response.PageSize.ShouldBe(25);
        endpoint.Response.TotalCount.ShouldBe(26);
        var hold = endpoint.Response.Items.ShouldHaveSingleItem();
        hold.Key.ShouldBe("chat-9");
        hold.HeldBy.ShouldBe(Person);
        hold.HeldAt.ShouldBe(at);
        hold.Reason.ShouldBe("waiting");
        hold.HeldByName.ShouldBe("pat");
        hold.HeldByNameState.ShouldBe("Shown");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AListAskedByACallerWhoseTokenStatesNoTenantIsRefusedBeforeTheHoldsAreRead()
    {
        Caller(Person.ToString("D"));
        var endpoint = Factory.Create<ListProbe>(Paged(25, 100), _holds.Object, _authentication.Object, _users.Object, _authorization.Object);

        await endpoint.HandleAsync(new ListPipelineKeyHoldsRequest(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
        _holds.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheListIsReadUnderTheReadPermission()
    {
        var list = Factory.Create<ListProbe>(_holds.Object, _authentication.Object, _users.Object, _authorization.Object);

        list.Definition.PreBuiltUserPolicies.ShouldNotBeNull().ShouldContain("pipelines:read");
        list.Definition.Routes.ShouldContain("/pipeline-keys/holds");
        list.Definition.Verbs.ShouldContain("GET");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheTwoRoutesAreGatedByThePermissionOfTheirOwn()
    {
        var place = Factory.Create<PlaceProbe>(_holds.Object, _authentication.Object);
        var release = Factory.Create<ReleaseProbe>(_holds.Object, _authentication.Object);

        place.Definition.PreBuiltUserPolicies.ShouldNotBeNull().ShouldContain("pipelines:hold");
        release.Definition.PreBuiltUserPolicies.ShouldNotBeNull().ShouldContain("pipelines:hold");
        place.Definition.Routes.ShouldBe(["/pipeline-keys/hold"]);
        release.Definition.Routes.ShouldBe(["/pipeline-keys/hold"]);
        place.Definition.Verbs.ShouldContain("POST");
        release.Definition.Verbs.ShouldContain("DELETE");
    }
}
