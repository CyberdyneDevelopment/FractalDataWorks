using System;
using System.Threading.Tasks;
using Fdw.Services.RateLimiting.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.RateLimiting.Tests;

/// <summary>
/// Tests that a policy's allowance is read from settings, and that a setting that cannot be used is a refusal naming it and
/// never a number made up in its place (FDW-1945).
/// </summary>
public sealed class RateLimitAllowancesTests
{
    private static Task<Fdw.Results.Result<RateLimitAllowance>> ReadAuthenticated(FakeEffectiveSettings settings, Guid? company = null)
        => RateLimitAllowances.Read(settings, RateLimitPolicies.Authenticated, company, NullLogger<RateLimitAllowancesTests>.Instance, TestContext.Current.CancellationToken);

    private static string NameOf(string policy, RateLimitAllowanceField field)
        => RateLimitAllowanceFields.SettingName(policy, field);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task EveryTierReadsTheNumbersItWasHeldToBeforeTheyWereSettings()
    {
        var settings = TodaysRateLimitSettings.All();

        foreach (var tier in TodaysRateLimitSettings.Tiers)
        {
            var result = await RateLimitAllowances.Read(settings, RateLimitPolicies.ByName(tier.Policy), null, NullLogger<RateLimitAllowancesTests>.Instance, TestContext.Current.CancellationToken);

            result.HasSucceeded(out var resultValue).ShouldBeTrue(tier.Policy);
            resultValue!.RequestsPerWindow.ShouldBe(tier.Requests);
            resultValue.Window.ShouldBe(TimeSpan.FromSeconds(tier.Seconds));
            resultValue.AllowBurst.ShouldBe(tier.Burst);
            resultValue.BurstLimit.ShouldBe(tier.BurstLimit);
            resultValue.Algorithm.Name.ShouldBe(tier.Algorithm);
            resultValue.SegmentsPerWindow.ShouldBe(tier.Segments);
            resultValue.QueueExceededRequests.ShouldBeFalse();
            resultValue.QueueLimit.ShouldBe(0);
            resultValue.Partitioning.Name.ShouldBe(tier.Partitioning);
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ASettingChangedIsWhatTheNextReadReturns()
    {
        var settings = TodaysRateLimitSettings.All();
        (await ReadAuthenticated(settings)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(500);

        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.RequestsPerWindow, "2500");

        (await ReadAuthenticated(settings)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(2500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACancelledReadOfASettingIsACancelAndNotAFailure()
    {
        var result = await ReadAuthenticated(TodaysRateLimitSettings.All().Cancel(NameOf("Authenticated", RateLimitAllowanceFields.RequestsPerWindow)));

        result.IsCancelled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task EverySettingThatIsNotSetIsARefusalNamingIt()
    {
        foreach (var field in RateLimitAllowanceFields.All)
        {
            var settings = TodaysRateLimitSettings.All().Remove(NameOf("Authenticated", field));

            var result = await ReadAuthenticated(settings);

            result.IsFailure.ShouldBeTrue(field.Name);
            result.CurrentMessage.ShouldNotBeNull();
            result.CurrentMessage.ShouldContain(NameOf("Authenticated", field));
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task AWordWhereANumberGoesIsARefusalNamingTheSetting()
    {
        var settings = TodaysRateLimitSettings.All();
        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.RequestsPerWindow, "lots");

        var result = await ReadAuthenticated(settings);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(NameOf("Authenticated", RateLimitAllowanceFields.RequestsPerWindow));
    }

    [Theory]
    [InlineData("RequestsPerWindow", "0")]
    [InlineData("RequestsPerWindow", "-5")]
    [InlineData("WindowSeconds", "0")]
    [InlineData("BurstLimit", "0")]
    [InlineData("SegmentsPerWindow", "0")]
    [InlineData("QueueLimit", "-1")]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ANumberTheLimiterCannotUseIsARefusalNamingTheSetting(string field, string value)
    {
        var settings = TodaysRateLimitSettings.All();
        settings.Set(RateLimitAllowanceFields.Prefix + ".Authenticated." + field, value);

        var result = await ReadAuthenticated(settings);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(RateLimitAllowanceFields.Prefix + ".Authenticated." + field);
        result.CurrentMessage.ShouldContain("'" + value + "'");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ANameThatIsNotAnAlgorithmIsARefusalNamingTheSetting()
    {
        var settings = TodaysRateLimitSettings.All();
        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.Algorithm, "Leaky");

        var result = await ReadAuthenticated(settings);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(NameOf("Authenticated", RateLimitAllowanceFields.Algorithm));
        result.CurrentMessage.ShouldContain("'Leaky'");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ANameThatIsNotAWayOfCountingCallersIsARefusalNamingTheSetting()
    {
        var settings = TodaysRateLimitSettings.All();
        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.Partitioning, "PerMoon");

        var result = await ReadAuthenticated(settings);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(NameOf("Authenticated", RateLimitAllowanceFields.Partitioning));
        result.CurrentMessage.ShouldContain("'PerMoon'");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task OnlyTheFirstSettingThatCannotBeUsedIsNamed()
    {
        var settings = TodaysRateLimitSettings.All();
        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.RequestsPerWindow, "0");
        TodaysRateLimitSettings.Set(settings, "Authenticated", RateLimitAllowanceFields.WindowSeconds, "0");

        var result = await ReadAuthenticated(settings);

        result.CurrentMessage.ShouldNotBeNull().ShouldContain(NameOf("Authenticated", RateLimitAllowanceFields.RequestsPerWindow));
        result.CurrentMessage.ShouldNotContain(NameOf("Authenticated", RateLimitAllowanceFields.WindowSeconds));
    }

    // ---- a company's own allowance (FDW-1946) -------------------------------------------------------------------------

    private static readonly Guid CompanyA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CompanyB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static string Requests => NameOf("Authenticated", RateLimitAllowanceFields.RequestsPerWindow);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACompanyWithItsOwnNumberIsHeldToItAndAnotherCompanyIsNot()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "2500");

        (await ReadAuthenticated(settings, CompanyA)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(2500);
        (await ReadAuthenticated(settings, CompanyB)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ARequestThatBelongsToNoCompanyIsHeldToTheServersNumber()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "2500");

        (await ReadAuthenticated(settings, null)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ClearingACompanysNumberReturnsItToTheServers()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "2500");
        (await ReadAuthenticated(settings, CompanyA)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(2500);

        settings.ClearForCompany(CompanyA, Requests);

        (await ReadAuthenticated(settings, CompanyA)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACompanysOwnNumberChangesOnlyThatSettingAndTheRestComeFromTheServer()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "2500");

        var allowance = (await ReadAuthenticated(settings, CompanyA)).ShouldHaveSucceeded()!;

        allowance.RequestsPerWindow.ShouldBe(2500);
        allowance.BurstLimit.ShouldBe(750);
        allowance.Algorithm.Name.ShouldBe("SlidingWindow");
        allowance.Partitioning.Name.ShouldBe("PerCaller");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ALockedServerValueIsHeldByEveryCompany()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "2500").Lock(Requests);

        (await ReadAuthenticated(settings, CompanyA)).ShouldHaveSucceeded()!.RequestsPerWindow.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACompanysNumberTheLimiterCannotUseIsARefusalNamingTheSetting()
    {
        var settings = TodaysRateLimitSettings.All().SetForCompany(CompanyA, Requests, "0");

        var result = await ReadAuthenticated(settings, CompanyA);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(Requests);
        (await ReadAuthenticated(settings, CompanyB)).IsSuccess.ShouldBeTrue();
    }
}
