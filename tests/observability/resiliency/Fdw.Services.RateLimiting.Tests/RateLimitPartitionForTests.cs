using System;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.RateLimiting.Abstractions;
using Fdw.Services.RateLimiting.Extensions;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Fdw.Services.RateLimiting.Tests;

/// <summary>
/// Tests that a policy's allowance is each caller's own (or each address's), not one that everyone under the policy shares, and
/// that the numbers and the way of counting are the policy's settings as they stand for each request (FDW-1945).
/// </summary>
public sealed class RateLimitPartitionForTests
{
    private readonly FakeEffectiveSettings _settings = TodaysRateLimitSettings.All();
    private readonly IServiceProvider _services;

    public RateLimitPartitionForTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IEffectiveSettingsProvider>(_settings)
            .AddLogging()
            .BuildServiceProvider();
        TodaysRateLimitSettings.Set(_settings, "Authenticated", RateLimitAllowanceFields.RequestsPerWindow, "5");
        TodaysRateLimitSettings.Set(_settings, "Standard", RateLimitAllowanceFields.RequestsPerWindow, "3");
    }

    private DefaultHttpContext CallerAt(string id, string address) => new DefaultHttpContext
    {
        RequestServices = _services,
        User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimDefinitions.sub.Name, id) }, "test")),
        Connection = { RemoteIpAddress = IPAddress.Parse(address) },
    };

    private DefaultHttpContext CallerOfCompany(Guid company, string id, string address) => new DefaultHttpContext
    {
        RequestServices = _services,
        User = new ClaimsPrincipal(new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimDefinitions.sub.Name, id),
                new Claim(ClaimDefinitions.tenantId.Name, company.ToString()),
            },
            "test")),
        Connection = { RemoteIpAddress = IPAddress.Parse(address) },
    };

    private DefaultHttpContext At(string address) => new DefaultHttpContext
    {
        RequestServices = _services,
        Connection = { RemoteIpAddress = IPAddress.Parse(address) },
    };

    // The step that reads the request's allowance runs before the limiter, as it does in the pipeline.
    private static async Task<HttpContext> Ready(string policyName, DefaultHttpContext context)
    {
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute(policyName)), "test"));
        await new RateLimitAllowanceMiddleware(_ => Task.CompletedTask).Invoke(context);
        return context;
    }

    private sealed class PolicyLimiter(IRateLimitPolicy policy) : IDisposable
    {
        private readonly PartitionedRateLimiter<HttpContext> _limiter =
            PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitingServiceExtensions.PartitionFor(policy, context));

        public async Task<bool> Acquired(DefaultHttpContext context)
        {
            using var lease = _limiter.AttemptAcquire(await Ready(policy.Name, context));
            return lease.IsAcquired;
        }

        // Uses up a caller's whole allowance, and says whether the next request was refused.
        public async Task<bool> RefusedAfter(Func<DefaultHttpContext> request, int allowance)
        {
            for (var used = 0; used < allowance; used++)
            {
                (await Acquired(request())).ShouldBeTrue();
            }

            return !await Acquired(request());
        }

        public void Dispose() => _limiter.Dispose();
    }

    private static PolicyLimiter LimiterFor(IRateLimitPolicy policy) => new(policy);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACallerThatUsesItsAllowanceDoesNotRefuseAnotherCaller()
    {
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);

        (await limiter.RefusedAfter(() => CallerAt("busy", "10.0.0.1"), 5)).ShouldBeTrue();
        (await limiter.Acquired(CallerAt("quiet", "10.0.0.1"))).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task AnAddressThatUsesItsAllowanceDoesNotRefuseAnotherAddress()
    {
        using var limiter = LimiterFor(RateLimitPolicies.Standard);

        (await limiter.RefusedAfter(() => At("10.0.0.1"), 3)).ShouldBeTrue();
        (await limiter.Acquired(At("10.0.0.2"))).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ASettingChangedHoldsFromTheNextRequest()
    {
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);
        (await limiter.RefusedAfter(() => CallerAt("busy", "10.0.0.1"), 5)).ShouldBeTrue();

        TodaysRateLimitSettings.Set(_settings, "Authenticated", RateLimitAllowanceFields.RequestsPerWindow, "8");

        // The caller was refused under 5; under 8 it has its whole new allowance, and is refused after that.
        (await limiter.RefusedAfter(() => CallerAt("busy", "10.0.0.1"), 8)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TheWayOfCountingCallersFollowsItsSetting()
    {
        TodaysRateLimitSettings.Set(_settings, "Standard", RateLimitAllowanceFields.Partitioning, "Shared");
        using var limiter = LimiterFor(RateLimitPolicies.Standard);

        (await limiter.RefusedAfter(() => At("10.0.0.1"), 3)).ShouldBeTrue();

        // Counted as one for everyone, another address is refused too.
        (await limiter.Acquired(At("10.0.0.2"))).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ARequestWithNoCallerUnderAPerCallerPolicyIsAFaultNotASharedBucket()
    {
        var context = await Ready(RateLimitPolicies.Authenticated.Name, new DefaultHttpContext { RequestServices = _services });

        Should.Throw<InvalidOperationException>(() => RateLimitingServiceExtensions.PartitionFor(RateLimitPolicies.Authenticated, context));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ASettingThatIsNotSetIsAFaultNamingItNotAMadeUpAllowance()
    {
        _settings.Remove(RateLimitAllowanceFields.SettingName("Authenticated", RateLimitAllowanceFields.WindowSeconds));

        var context = await Ready(RateLimitPolicies.Authenticated.Name, CallerAt("any", "10.0.0.1"));

        var fault = Should.Throw<UnsuccessfulResultException>(() => RateLimitingServiceExtensions.PartitionFor(RateLimitPolicies.Authenticated, context));

        fault.Message.ShouldContain("RateLimit.Authenticated.WindowSeconds");
    }

    // ---- a company's own allowance (FDW-1946) -------------------------------------------------------------------------

    private static readonly Guid CompanyA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CompanyB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static string Requests => RateLimitAllowanceFields.SettingName("Authenticated", RateLimitAllowanceFields.RequestsPerWindow);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACompanysCallersAreHeldToItsOwnAllowanceAndAnotherCompanysAreNot()
    {
        _settings.SetForCompany(CompanyA, Requests, "3");
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);

        (await limiter.RefusedAfter(() => CallerOfCompany(CompanyA, "a1", "10.0.0.1"), 3)).ShouldBeTrue();
        (await limiter.RefusedAfter(() => CallerOfCompany(CompanyB, "b1", "10.0.0.1"), 5)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ALockedServerNumberHoldsForACompanysCallers()
    {
        _settings.SetForCompany(CompanyA, Requests, "3").Lock(Requests);
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);

        (await limiter.RefusedAfter(() => CallerOfCompany(CompanyA, "a1", "10.0.0.1"), 5)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TwoCompaniesHeldToDifferentNumbersDoNotShareASharedBucket()
    {
        TodaysRateLimitSettings.Set(_settings, "Authenticated", RateLimitAllowanceFields.Partitioning, "Shared");
        _settings.SetForCompany(CompanyA, Requests, "2");
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);

        (await limiter.RefusedAfter(() => CallerOfCompany(CompanyA, "a1", "10.0.0.1"), 2)).ShouldBeTrue();

        // Company B is held to the server's 5, in a bucket of its own: company A using up its 2 did not touch it.
        (await limiter.Acquired(CallerOfCompany(CompanyB, "b1", "10.0.0.2"))).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TwoCompaniesHeldToTheSameNumbersShareASharedBucketAsTheWayOfCountingSays()
    {
        TodaysRateLimitSettings.Set(_settings, "Authenticated", RateLimitAllowanceFields.Partitioning, "Shared");
        using var limiter = LimiterFor(RateLimitPolicies.Authenticated);

        (await limiter.RefusedAfter(() => CallerOfCompany(CompanyA, "a1", "10.0.0.1"), 5)).ShouldBeTrue();

        // Counted as one for everyone and both held to 5, company B's caller meets the bucket company A used up.
        (await limiter.Acquired(CallerOfCompany(CompanyB, "b1", "10.0.0.2"))).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACompanyClaimThatIsNotACompanyIdIsAFaultNotTheServersAllowance()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = _services,
            User = new ClaimsPrincipal(new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimDefinitions.sub.Name, "any"),
                    new Claim(ClaimDefinitions.tenantId.Name, "not-a-company"),
                },
                "test")),
        };

        var fault = await Should.ThrowAsync<InvalidOperationException>(() => Ready(RateLimitPolicies.Authenticated.Name, context));

        fault.Message.ShouldContain(ClaimDefinitions.tenantId.Name);
    }
}
