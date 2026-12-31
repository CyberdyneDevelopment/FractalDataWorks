using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Multitenancy.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// FDW-9648: a sign-in states the RFC 8707 resource and the RFC 9396 authorization details it wants. The runner carries every granted detail
/// when none is asked for, the asked-for ones when each is granted, and refuses the rest; a resource the flow does not mint for is refused.
/// What the caller is granted is what this platform's steps contributed as authorization_details.
/// </summary>
public sealed class AccessRequestRunnerTests
{
    private const string Audience = "test-audience";
    private const string Larosai = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";
    private const string Cyberdyne = "0d6e2f1a-5b4c-4e3d-8a9f-7c6b5a4e3d2c";

    [Fact]
    [Trait("Priority", "P0")]
    public async Task NothingAskedCarriesEveryGrantedDetail()
    {
        var (runner, issuer) = Build(Grants(Larosai, Cyberdyne));

        var result = await runner.Run(Flow(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        issuer.LastRequest!.AuthorizationDetails.ShouldBe([Detail(Larosai), Detail(Cyberdyne)]);
        issuer.LastRequest.Claims.ShouldNotContainKey(ClaimDefinitions.authorization_details.Name);
        issuer.LastRequest.Audience.ShouldBe(Audience);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AskedForDetailsThatAreGrantedAreCarriedAsAsked()
    {
        var (runner, issuer) = Build(Grants(Larosai, Cyberdyne));

        var result = await runner.Run(Flow(), Asking([], Cyberdyne), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        issuer.LastRequest!.AuthorizationDetails.ShouldBe([Detail(Cyberdyne)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AskingForMoreThanIsGrantedIsRefusedAndNothingIsIssued()
    {
        var (runner, issuer) = Build(Grants(Larosai));

        var result = await runner.Run(Flow(), Asking([], Cyberdyne), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("invalid_authorization_details");
        issuer.IssueCount.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailAnExternalProviderStatesIsNotAGrant()
    {
        var (runner, issuer) = Build(Grants(ClaimSources.External, Larosai));

        var nothingAsked = await runner.Run(Flow(), TestContext.Current.CancellationToken);
        var asked = await runner.Run(Flow(), Asking([], Larosai), TestContext.Current.CancellationToken);

        nothingAsked.IsSuccess.ShouldBeTrue(nothingAsked.CurrentMessage);
        issuer.LastRequest!.AuthorizationDetails.ShouldBeEmpty();
        asked.IsFailure.ShouldBeTrue();
        asked.CurrentMessage.ShouldNotBeNull().ShouldContain("invalid_authorization_details");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AResourceTheFlowMintsForIsTheTokensAudience()
    {
        var (runner, issuer) = Build(Grants(Larosai));

        var result = await runner.Run(Flow(), Asking([Audience]), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        issuer.LastRequest!.Audience.ShouldBe(Audience);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("https://other.test")]
    [InlineData("TEST-AUDIENCE")]
    public async Task AResourceTheFlowDoesNotMintForIsRefusedAsInvalidTarget(string resource)
    {
        var (runner, issuer) = Build(Grants(Larosai));

        var result = await runner.Run(Flow(), Asking([Audience, resource]), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("invalid_target");
        issuer.IssueCount.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASuspendedSignInStillAnswersWhatItAskedFor()
    {
        var calls = 0;
        var redirects = new HostileStep
        {
            Contributes = Grants(Larosai).Contributes,
            AuthenticationMethods = ["pwd"],
            Behaviour = context => ++calls == 1
                ? new StepOutcome.Challenge(new Uri("https://idp.test/authorize"), "state")
                : Grants(Larosai).Behaviour(context),
        };
        var (runner, issuer) = Build(redirects);

        var started = await runner.Run(Flow(), Asking([], Cyberdyne), TestContext.Current.CancellationToken);
        var resumed = await runner.Resume(((FlowResult.Suspended)started.ShouldHaveSucceeded()).ResumeToken, TestContext.Current.CancellationToken);

        resumed.IsFailure.ShouldBeTrue();
        resumed.CurrentMessage.ShouldNotBeNull().ShouldContain("invalid_authorization_details");
        issuer.IssueCount.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AStoredExecutionKeepsWhatTheSignInAskedFor()
    {
        var context = new AuthenticationContext { Requested = Asking([Audience], Cyberdyne) };

        var read = AuthenticationContextData.FromContext(context).ToContext();

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().Requested.Resources.ShouldBe([Audience]);
        read.ShouldHaveSucceeded().Requested.AuthorizationDetails.ShouldHaveSingleItem().Identifiers.ShouldBe([Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AnExecutionStoredBeforeTheRequestAsksForNothing()
    {
        var read = new AuthenticationContextData().ToContext();

        read.ShouldHaveSucceeded().Requested.Resources.ShouldBeEmpty();
        read.ShouldHaveSucceeded().Requested.AuthorizationDetails.ShouldBeEmpty();
    }

    private static (AuthenticationRunner Runner, RecordingIssuer Issuer) Build(HostileStep signsIn)
    {
        var issuer = new RecordingIssuer();
        return (new AuthenticationRunner(
            new CountingAcrPolicy(), issuer, new Mock<ISessionStore>(MockBehavior.Strict).Object, new InMemoryExecutions(),
            new StaticFlowProvider(Flow()), new NamedSteps().Add("signs-in", signsIn).Lookup, new Mock<ITenantProvider>().Object, new Mock<ITenantAccess>().Object,
            new RecordingSignIns(), new NothingEndedRecheck()), issuer);
    }

    private static AuthenticationFlow Flow() => new()
    {
        Name = "test-flow",
        Steps = FlowSteps.Named("signs-in"),
        RequiredPermissions = [],
        Audience = Audience,
        ExecutionLifetime = TimeSpan.FromMinutes(5),
        SecretManagerName = "TestSecrets",
        SecretKeyName = "TEST_EXECUTION_KEY",
    };

    private static HostileStep Grants(params string[] tenants) => Grants(ClaimSources.Local, tenants);

    // A step that signs the caller in and states, as this platform or as an external provider, the tenant details the caller is granted.
    private static HostileStep Grants(IClaimSource source, params string[] tenants) => new()
    {
        Contributes = [ContextElements.Subject, ContextElements.Principal, ContextElements.Decision, ContextElements.Claims],
        AuthenticationMethods = ["pwd"],
        Behaviour = _ => new StepOutcome.Contributed(new ContextContribution
        {
            Subject = new Subject { Issuer = "test", SubjectId = "abc", AuthenticatedAt = DateTimeOffset.UtcNow },
            Principal = new Principal { Id = Guid.CreateVersion7(), TenantId = Guid.CreateVersion7() },
            Decision = new Decision { Permitted = true, Reason = "test" },
            Claims = [.. tenants.Select(tenant => new Claim
            {
                Type = ClaimDefinitions.authorization_details.Name,
                Value = Detail(tenant),
                Source = source,
            })],
        }),
    };

    private static AccessRequest Asking(string[] resources, params string[] tenants) => new()
    {
        Resources = resources,
        AuthorizationDetails = [.. tenants.Select(tenant => new AuthorizationDetail("tenant", [], [], [], [tenant], []))],
    };

    private static string Detail(string tenant)
        => AuthorizationDetailsJson.WriteDetail(new AuthorizationDetail("tenant", [], [], [], [tenant], []));
}
