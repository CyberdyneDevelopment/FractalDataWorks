using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// The steps OwnTenantAudience.feature adds to UserAudienceSteps (FDW-8386): the host's setting, who administers which tenant, and what was read.
/// </summary>
[Binding]
internal sealed class OwnTenantAudienceSteps
{
    private readonly UserAudienceScenario _scenario;
    private Result? _registered;
    private UserAudiencePolicy? _policy;

    public OwnTenantAudienceSteps(UserAudienceScenario scenario) => _scenario = scenario;

    [Given("{string} is homed in {string}")]
    public void GivenHomedIn(string username, string tenant)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.Home = _scenario.Tenant(tenant);
    }

    [Given("tenant administrators may set their own tenant")]
    public void GivenTheSettingIsOn() => _scenario.OwnTenantAllowed = true;

    [Given("the caller administers {string}")]
    public void GivenAnAdministratorOf(string tenant)
    {
        _scenario.ActingIn = _scenario.Tenant(tenant);
        _scenario.HoldsAdminRole = true;
    }

    [Given("the caller acts in {string} without administering it")]
    public void GivenAMemberOf(string tenant)
    {
        _scenario.ActingIn = _scenario.Tenant(tenant);
        _scenario.HoldsAdminRole = false;
    }

    [When("the users domain registers on a host that states no value for the setting")]
    public void WhenRegisteredWithNoValue() => Register(null);

    [When("the users domain registers on a host that states {string} for the setting")]
    public void WhenRegisteredWith(string value) => Register(value);

    [Then("tenant administrators may not set their own tenant as an audience")]
    public void ThenItIsOff() => ThenTheSettingIs(false);

    [Then("tenant administrators may set their own tenant as an audience")]
    public void ThenItIsOn() => ThenTheSettingIs(true);

    [Then("the registration fails")]
    public void ThenTheRegistrationFails() => _registered.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("neither the user nor the tenant was read")]
    public void ThenNothingWasRead()
    {
        _scenario.UserReads.ShouldBe(0);
        ThenNoTenantWasRead();
    }

    [Then("no tenant was read")]
    public void ThenNoTenantWasRead() => _scenario.TenantReads.ShouldBe(0);

    private void ThenTheSettingIs(bool on)
    {
        _registered.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_registered.ShouldNotBeNull().CurrentMessage);
        _policy.ShouldNotBeNull().TenantAdministratorsSetOwnAudience.ShouldBe(on);
    }

    private void Register(string? value)
    {
        var builder = Host.CreateApplicationBuilder();
        if (value is not null)
        {
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Users:Default:TenantAdministratorsSetOwnAudience"] = value });
        }

        _registered = new DefaultUserServiceType().Register(builder, null).WithoutValue();
        if (_registered.ShouldNotBeNull().IsFailure)
            return;

        using var host = builder.Build();
        _policy = host.Services.GetService<UserAudiencePolicy>();
    }
}
