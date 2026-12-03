using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-3097: the queue route lists the scheduler's own runs. A platform administrator reads every tenant's; anyone else reads their own
/// tenant's only, is not told which run of another tenant holds theirs back, and is refused when the request carries no tenant.
/// </summary>
[Trait("Category", "Security")]
public class PipelineRunQueueEndpointTests
{
    private static readonly Guid TenantA = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid TenantB = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly PipelineRunLimitValues Limits = new(8, 8);

    private sealed class Queue(PipelineRunScheduler scheduler, RunningFlows running, IPipelineKeyHolds holds, IUserConfigurationProvider users, IAuthorizationService authorization)
        : ListPipelineRunQueueEndpointBase(NullLogger.Instance, scheduler, running, holds, users, authorization);

    // An answer with no hold on it asks nothing about users, so any call to either of these fails the test.
    private static IUserConfigurationProvider NoUsers => new Mock<IUserConfigurationProvider>(MockBehavior.Strict).Object;

    private static IAuthorizationService Unasked => new Mock<IAuthorizationService>(MockBehavior.Strict).Object;

    private static IAuthorizationService MayReadUsers(bool may)
    {
        var authorization = new Mock<IAuthorizationService>(MockBehavior.Strict);
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), "users:read")).ReturnsAsync(may ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        return authorization.Object;
    }

    private static Mock<IUserConfigurationProvider> Users(IGenericResult<IReadOnlyList<UserDomainConfiguration>> answered)
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.As<IDomainRecordProvider<UserDomainConfiguration>>()
            .Setup(u => u.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answered);
        return users;
    }

    // Runs that state no key are never looked up, so any call to this one fails the test.
    private static IPipelineKeyHolds NeverRead => new Mock<IPipelineKeyHolds>(MockBehavior.Strict).Object;

    private static Mock<IPipelineKeyHolds> Holding(IGenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>> answered)
    {
        var holds = new Mock<IPipelineKeyHolds>(MockBehavior.Strict);
        holds.Setup(h => h.Standing(It.IsAny<IReadOnlyCollection<PipelineTenantKey>>(), It.IsAny<CancellationToken>())).ReturnsAsync(answered);
        return holds;
    }

    private static Mock<IPipelineKeyHolds> Holding(params (PipelineTenantKey Key, PipelineKeyStandingHold Hold)[] held) =>
        Holding(GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Success(held.ToDictionary(h => h.Key, h => h.Hold)));

    private static PipelineRunIdentity Run(string pipeline, Guid? tenant) => new(Guid.NewGuid(), Guid.NewGuid(), pipeline, tenant);

    private static PipelineRunClaim Claim(PipelineRunIdentity run, params string[] tables) => PipelineRunClaim.Writing(run, tables, Limits, null);

    // The refresh interval and, since FDW-5242, whether run events reach the hub; a null value is a setting that is not set.
    private sealed class Settings(int? seconds, bool? relay) : IEffectiveSettingsProvider
    {

        public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
            => TryGetEffectiveValue<T>(settingName, out var value, tenantId, roleName)
                ? GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Of(value))
                : GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Nothing);

        public bool TryGetEffectiveValue<T>(string settingName, out T value, Guid? tenantId = null, string? roleName = null)
        {
            if (string.Equals(settingName, SettingDefinitions.PipelineEventRelayEnabled, StringComparison.Ordinal))
            {
                value = relay is { } on ? (T)(object)on : default!;
                return relay is not null;
            }

            value = seconds is { } set && settingName == SettingDefinitions.LiveViewRefreshSeconds ? (T)(object)set : default!;
            return seconds is not null && settingName == SettingDefinitions.LiveViewRefreshSeconds;
        }
    }

    // The tenant is the one the token states, the way every host has it (FDW-6977): the ETL host resolves no tenant per request, so no tenant context stands in for it here.
    private static Action<DefaultHttpContext> Caller(bool platformAdmin, int? refreshSeconds = 2, bool? relay = false, Guid? tenant = null) => ctx =>
    {
        var claims = new List<Claim> { new("sub", "caller") };
        if (tenant is { } own)
            claims.Add(new Claim(ClaimDefinitions.tenantId.Name, own.ToString("D")));

        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdmin);
        roles.SetupGet(r => r.AdminRoleName).Returns("Admin");
        ctx.AddTestServices(s =>
        {
            s.AddSingleton(roles.Object);
            s.AddSingleton<IEffectiveSettingsProvider>(new Settings(refreshSeconds, relay));
        });
    };

    // Tenant A runs "Orders" writing store//t; tenant B's "Refunds" waits for that table; tenant B also has a run of its own in flight that holds
    // a second run of its own back.
    private static async Task<(PipelineRunScheduler Scheduler, PipelineRunIdentity A, PipelineRunIdentity BWaitsForA, PipelineRunIdentity BRunning, PipelineRunIdentity BWaitsForB)> Queued()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var a = Run("Orders", TenantA);
        var bWaitsForA = Run("Refunds", TenantB);
        var bRunning = Run("Ledger", TenantB);
        var bWaitsForB = Run("Audit", TenantB);
        await scheduler.Enter(Claim(a, "store//t"), TestContext.Current.CancellationToken);
        scheduler.Queue(Claim(bWaitsForA, "store//t"));
        await scheduler.Enter(Claim(bRunning, "store//u"), TestContext.Current.CancellationToken);
        scheduler.Queue(Claim(bWaitsForB, "store//u"));
        return (scheduler, a, bWaitsForA, bRunning, bWaitsForB);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APlatformAdministratorReadsEveryTenantsRunsWithWhatHoldsEachBack()
    {
        var (scheduler, a, bWaitsForA, bRunning, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Running.Select(r => r.ExecutionId).ShouldBe([a.ExecutionId, bRunning.ExecutionId]);
        endpoint.Response.Waiting.Count.ShouldBe(2);
        var refunds = endpoint.Response.Waiting.Single(r => r.ExecutionId == bWaitsForA.ExecutionId);
        refunds.TenantId.ShouldBe(TenantB);
        refunds.WaitReason.ShouldBe("SharedTable");
        refunds.BlockedByExecutionId.ShouldBe(a.ExecutionId);
        refunds.Table.ShouldBe("store//t");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantReadsItsOwnRunsOnlyAndIsNotToldWhichRunOfAnotherTenantHoldsOneBack()
    {
        var (scheduler, _, bWaitsForA, bRunning, bWaitsForB) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: false, tenant: TenantB), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Running.ShouldHaveSingleItem().ExecutionId.ShouldBe(bRunning.ExecutionId);
        endpoint.Response.Waiting.Select(r => r.ExecutionId).ShouldBe([bWaitsForA.ExecutionId, bWaitsForB.ExecutionId]);
        var behindAnotherTenant = endpoint.Response.Waiting[0];
        behindAnotherTenant.WaitReason.ShouldBe("SharedTable");
        behindAnotherTenant.BlockedByExecutionId.ShouldBeNull();
        behindAnotherTenant.Table.ShouldBeNull();
        var behindItsOwn = endpoint.Response.Waiting[1];
        behindItsOwn.BlockedByExecutionId.ShouldBe(bRunning.ExecutionId);
        behindItsOwn.Table.ShouldBe("store//u");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARunInFlightThatTheHostFollowsListsItsComponentsAndTheOthersListNone()
    {
        var (scheduler, a, bWaitsForA, bRunning, _) = await Queued();
        var flows = new RunningFlows();
        using var live = flows.Begin(a.ExecutionId);
        using var graph = live.Open([new FlowLiveComponent("src", 1, true), new FlowLiveComponent("dst", 2, false)], () => []);
        graph.ComponentStarted("src");
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, flows, NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        var followed = endpoint.Response.Running.Single(r => r.ExecutionId == a.ExecutionId);
        followed.Components.ShouldNotBeNull();
        followed.Components!.Select(c => c.Name).ShouldBe(["src", "dst"], ignoreOrder: true);
        var src = followed.Components.Single(c => c.Name == "src");
        src.Stage.ShouldBe(1);
        src.StartedAt.ShouldNotBeNull();
        src.EndedAt.ShouldBeNull();
        var dst = followed.Components.Single(c => c.Name == "dst");
        dst.StartedAt.ShouldBeNull();
        dst.Rows.ShouldBeNull();
        endpoint.Response.Running.Single(r => r.ExecutionId == bRunning.ExecutionId).Components.ShouldBeNull();
        endpoint.Response.Waiting.Single(r => r.ExecutionId == bWaitsForA.ExecutionId).Components.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARunSaysTheKeyItClaimsAndWhereItsClaimStandsAndARunWithNoKeySaysNeither()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var keyed = Run("Chat", TenantA);
        var queuedKeyed = Run("Chat", TenantA);
        var plain = Run("Orders", TenantA);
        await scheduler.Enter(Claim(keyed, "store//chat") with { StatedKey = "c-9" }, TestContext.Current.CancellationToken);
        await scheduler.Enter(Claim(plain, "store//t"), TestContext.Current.CancellationToken);
        scheduler.Queue(Claim(queuedKeyed, "store//chat") with { StatedKey = "c-9" });
        scheduler.ClaimStands(keyed.ExecutionId, PipelineRunClaimStates.ByName("Waiting"));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: false, tenant: TenantA), scheduler, new RunningFlows(), Holding().Object, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        var asking = endpoint.Response.Running.Single(r => r.ExecutionId == keyed.ExecutionId);
        asking.Key.ShouldBe("c-9");
        asking.ClaimState.ShouldBe("Waiting");
        var silent = endpoint.Response.Running.Single(r => r.ExecutionId == plain.ExecutionId);
        silent.Key.ShouldBeNull();
        silent.ClaimState.ShouldBeNull();
        var notYetAsked = endpoint.Response.Waiting.ShouldHaveSingleItem();
        notYetAsked.Key.ShouldBe("c-9");
        notYetAsked.ClaimState.ShouldBeNull();
    }

    // Two tenants, each with a run on the key "c-9"; tenant A also has a second run on it, a run with no key, and a run on "c-10", which nobody holds.
    private static async Task<(PipelineRunScheduler Scheduler, PipelineRunIdentity Held, PipelineRunIdentity HeldBehind, PipelineRunIdentity Free, PipelineRunIdentity Other)> Keyed()
    {
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        var held = Run("Chat", TenantA);
        var heldBehind = Run("Chat", TenantA);
        var free = Run("Chat", TenantA);
        var other = Run("Chat", TenantB);
        await scheduler.Enter(Claim(held, "store//chat") with { StatedKey = "c-9" }, TestContext.Current.CancellationToken);
        await scheduler.Enter(Claim(free, "store//f") with { StatedKey = "c-10" }, TestContext.Current.CancellationToken);
        await scheduler.Enter(Claim(Run("Orders", TenantA), "store//t"), TestContext.Current.CancellationToken);
        scheduler.Queue(Claim(heldBehind, "store//chat") with { StatedKey = "c-9" });
        await scheduler.Enter(Claim(other, "store//o") with { StatedKey = "c-9" }, TestContext.Current.CancellationToken);
        return (scheduler, held, heldBehind, free, other);
    }

    // The real hold service over the stored row, so the queue is held to what the database answers for a key longer than its column (FDW-8087).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8087")]
    public async Task ARunOnAHeldKeyLongerThanItsColumnStillSaysTheHold()
    {
        var key = new string('k', 500);
        var scheduler = new PipelineRunScheduler(TimeProvider.System);
        await scheduler.Enter(Claim(Run("Chat", TenantA), "store//chat") with { StatedKey = key }, TestContext.Current.CancellationToken);
        var row = new EtlPipelineKeyHoldRecord
        {
            TenantId = TenantA, ClaimKey = $"{TenantA:D}:{key}"[..400], HeldBy = Guid.NewGuid(), HeldAt = DateTimeOffset.UtcNow, Reason = "waiting for an answer",
        };
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineKeyHoldRecord>>.Success([row]));
        var holds = new PipelineKeyHoldService(gateway.Object, "OpsDb", new PipelineRunClaimSettings(60, 20, 5, 30000), NullLogger<PipelineKeyHoldService>.Instance);
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds, NoUsers, MayReadUsers(false));

        await endpoint.HandleAsync(CancellationToken.None);

        var item = endpoint.Response.Running.ShouldHaveSingleItem();
        item.Key.ShouldBe(key);
        item.Hold.ShouldNotBeNull().Key.ShouldBe(new string('k', 363));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8012")]
    public async Task EachRunOnAHeldKeySaysTheHoldAndAllTheListedKeysAreOneRead()
    {
        var (scheduler, held, heldBehind, free, other) = await Keyed();
        var at = DateTimeOffset.Parse("2026-11-26T12:00:00+00:00");
        var person = Guid.NewGuid();
        var holds = Holding((new PipelineTenantKey(TenantA, "c-9"), new PipelineKeyStandingHold("c-9", person, at, "waiting for an answer")));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds.Object, NoUsers, MayReadUsers(false));

        await endpoint.HandleAsync(CancellationToken.None);

        var all = endpoint.Response.Running.Concat(endpoint.Response.Waiting).ToDictionary(r => r.ExecutionId);
        foreach (var run in new[] { held, heldBehind })
        {
            var hold = all[run.ExecutionId].Hold.ShouldNotBeNull();
            (hold.Key, hold.HeldBy, hold.HeldAt, hold.Reason).ShouldBe(("c-9", person, at, "waiting for an answer"));
            (hold.HeldByName, hold.HeldByNameState).ShouldBe(((string?)null, "NotPermitted"));
        }

        all[free.ExecutionId].Hold.ShouldBeNull();
        all[other.ExecutionId].Hold.ShouldBeNull("the hold is tenant A's");
        holds.Verify(h => h.Standing(It.IsAny<IReadOnlyCollection<PipelineTenantKey>>(), It.IsAny<CancellationToken>()), Times.Once);
        holds.Verify(h => h.Standing(
            It.Is<IReadOnlyCollection<PipelineTenantKey>>(keys => keys.Count == 3
                && keys.Contains(new PipelineTenantKey(TenantA, "c-9"))
                && keys.Contains(new PipelineTenantKey(TenantA, "c-10"))
                && keys.Contains(new PipelineTenantKey(TenantB, "c-9"))),
            It.IsAny<CancellationToken>()));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantsQueueLooksUpTheKeysOfItsOwnRunsOnly()
    {
        var (scheduler, _, _, _, other) = await Keyed();
        var holds = Holding();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: false, tenant: TenantB), scheduler, new RunningFlows(), holds.Object, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.Response.Running.ShouldHaveSingleItem().ExecutionId.ShouldBe(other.ExecutionId);
        holds.Verify(h => h.Standing(
            It.Is<IReadOnlyCollection<PipelineTenantKey>>(keys => keys.Count == 1 && keys.Contains(new PipelineTenantKey(TenantB, "c-9"))),
            It.IsAny<CancellationToken>()));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8012")]
    public async Task HoldsThatCannotBeReadRefuseTheQueueWithItsOwnCodeAndNeverAnswerAsIfNoKeyWereHeld()
    {
        var (scheduler, _, _, _, _) = await Keyed();
        var holds = Holding(GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Failure(
            PipelineRunClaimLog.HoldsNotRead(NullLogger.Instance, "the database is away")));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds.Object, NoUsers, Unasked);
        using var body = new MemoryStream();
        endpoint.HttpContext.Response.Body = body;

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
        Encoding.UTF8.GetString(body.ToArray()).ShouldContain("PIPELINESANSWERS-70001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8012")]
    public async Task ACallerWhoGoesAwayWhileTheHoldsAreReadIsACancelAndNotAFailedRead()
    {
        var (scheduler, _, _, _, _) = await Keyed();
        var holds = Holding(GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Failure(
            PipelineRunClaimLog.HoldsNotRead(NullLogger.Instance, "the read was cancelled")));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds.Object, NoUsers, Unasked);
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => endpoint.HandleAsync(gone.Token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8022")]
    public async Task ACallerWhoMayReadUsersIsShownWhoPlacedEachHoldFromOneRead()
    {
        var (scheduler, held, heldBehind, _, _) = await Keyed();
        var person = Guid.NewGuid();
        var holds = Holding((new PipelineTenantKey(TenantA, "c-9"), new PipelineKeyStandingHold("c-9", person, DateTimeOffset.UtcNow, "waiting")));
        var users = Users(GenericResult<IReadOnlyList<UserDomainConfiguration>>.Success([new UserDomainConfiguration { Id = person, Name = "pat" }]));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds.Object, users.Object, MayReadUsers(true));

        await endpoint.HandleAsync(CancellationToken.None);

        var all = endpoint.Response.Running.Concat(endpoint.Response.Waiting).ToDictionary(r => r.ExecutionId);
        foreach (var run in new[] { held, heldBehind })
        {
            var hold = all[run.ExecutionId].Hold.ShouldNotBeNull();
            (hold.HeldByName, hold.HeldByNameState).ShouldBe(("pat", "Shown"));
        }

        users.As<IDomainRecordProvider<UserDomainConfiguration>>().Verify(u => u.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8022")]
    public async Task UsersThatCannotBeReadRefuseTheQueueForACallerWhoMayReadThem()
    {
        var (scheduler, _, _, _, _) = await Keyed();
        var holds = Holding((new PipelineTenantKey(TenantA, "c-9"), new PipelineKeyStandingHold("c-9", Guid.NewGuid(), DateTimeOffset.UtcNow, "waiting")));
        var users = Users(GenericResult<IReadOnlyList<UserDomainConfiguration>>.Failure(new GenericMessage("the users are away")));
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, new RunningFlows(), holds.Object, users.Object, MayReadUsers(true));
        using var body = new MemoryStream();
        endpoint.HttpContext.Response.Body = body;

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
        Encoding.UTF8.GetString(body.ToArray()).ShouldContain("PIPELINESANSWERS-70002");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheAnswerCarriesTheRefreshIntervalTheSettingGivesTheCaller()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true, refreshSeconds: 5), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.Response.RefreshSeconds.ShouldBe(5);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASettingThatIsNotSetAnswersNoIntervalAndAssumesNone()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true, refreshSeconds: null), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.RefreshSeconds.ShouldBeNull();
        endpoint.Response.Running.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnIntervalThatIsNotPositiveIsNotAnswered()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true, refreshSeconds: 0), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.Response.RefreshSeconds.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherTenantSeesNothingOfATenantsRuns()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: false, tenant: Guid.NewGuid()), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Running.ShouldBeEmpty();
        endpoint.Response.Waiting.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARequestWithNoTenantFromSomeoneWhoDoesNotAdministerThePlatformIsRefused()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: false), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW5242")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAnswerSaysWhetherRunEventsReachTheHub(bool relay)
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true, relay: relay), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.RelayEnabled.ShouldBe(relay);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW5242")]
    public async Task ARelaySettingThatCannotBeReadRefusesTheRequestAndIsNeverTakenAsOff()
    {
        var (scheduler, _, _, _, _) = await Queued();
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true, relay: null), scheduler, new RunningFlows(), NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBeGreaterThanOrEqualTo(500);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW5232")]
    public async Task ARunInFlightCarriesWhatWaitsInItsLinksWhatItsComponentsHoldAndItsTotalsAtOneSampleTime()
    {
        var (scheduler, a, bWaitsForA, _, _) = await Queued();
        var flows = new RunningFlows();
        using var live = flows.Begin(a.ExecutionId);
        using var graph = live.Open(
            [new FlowLiveComponent("src", 1, true), new FlowLiveComponent("dst", 2, false)],
            () => [new FlowLinkCount(new FlowLink("src", "output", "dst", "input"), 10, 2, 400) { QueuedBytes = 120, QueuedBatches = 1, Blocked = TimeSpan.FromMilliseconds(30) }],
            name => string.Equals(name, "dst", StringComparison.OrdinalIgnoreCase) ? new FlowHeldCount(300, 3, 500) : new FlowHeldCount(0, 0, 0));
        graph.ComponentStarted("src");
        graph.ComponentStarted("dst");
        var endpoint = Factory.Create<Queue>(Caller(platformAdmin: true), scheduler, flows, NeverRead, NoUsers, Unasked);

        await endpoint.HandleAsync(CancellationToken.None);

        var run = endpoint.Response.Running.Single(r => r.ExecutionId == a.ExecutionId);
        run.SampledAt.ShouldNotBeNull();
        run.QueuedBytes.ShouldBe(120);
        run.HeldBytes.ShouldBe(300);
        run.TotalBytes.ShouldBe(420);
        run.BytesMeasure.ShouldBe("EstimatedValueBytes");
        var link = run.Links.ShouldNotBeNull().ShouldHaveSingleItem();
        (link.Bytes, link.Batches, link.QueuedBytes, link.QueuedBatches, link.BlockedMs).ShouldBe((400L, 2L, 120L, 1L, 30L));
        var components = run.Components.ShouldNotBeNull();
        components.Single(c => c.Name == "dst").HeldBytes.ShouldBe(300);
        components.Single(c => c.Name == "dst").PeakHeldBytes.ShouldBe(500);
        components.Single(c => c.Name == "src").BlockedMs.ShouldBe(30, "a component waits on the links it writes");
        endpoint.Response.Waiting.Single(r => r.ExecutionId == bWaitsForA.ExecutionId).SampledAt.ShouldBeNull("a run that waits has no figures");
    }
}
