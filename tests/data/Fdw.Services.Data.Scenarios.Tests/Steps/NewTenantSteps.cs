using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps for a new tenant and the roles it starts with (FDW-10579).</summary>
[Binding]
internal sealed class NewTenantSteps
{
    private readonly ScenarioState _state;
    private readonly NewTenantState _tenant;

    public NewTenantSteps(ScenarioState state, NewTenantState tenant)
    {
        _state = state;
        _tenant = tenant;
    }

    [Given("the roles of the global tenant's default organization are read")]
    public async Task GlobalRolesRead() => _tenant.GlobalRoles = await GlobalRoles().ConfigureAwait(false);

    [Given("a platform administrator makes a person, and a tenant with that person as its first administrator")]
    [When("a platform administrator makes a person, and a tenant with that person as its first administrator")]
    public async Task TenantMade()
    {
        var username = $"scenario_tenant_{Guid.NewGuid():N}";
        _tenant.Username = username;
        var (administrator, token) = await FirstAdministratorCalls.Make(_state, username, CancellationToken.None).ConfigureAwait(false);
        _tenant.Administrator = administrator;
        var tenant = await NewTenantCalls.MakeTenant(_state, _tenant.Name, administrator, CancellationToken.None).ConfigureAwait(false);
        _tenant.TenantId = tenant;
        _tenant.Token = await NewTenantCalls.SwitchTo(_state, token, tenant, CancellationToken.None).ConfigureAwait(false);
        _tenant.Organization = await NewTenantCalls.DefaultOrganization(_state, _tenant.Token, CancellationToken.None).ConfigureAwait(false);
    }

    [When("the first administrator makes a second organization with the roles of the first")]
    public async Task SecondOrganizationMade()
    {
        _state.Last = await NewTenantCalls.Send(_state, _tenant.Token, HttpMethod.Post, "/organizations", new
        {
            name = "Second", slug = "second", copyRolesFrom = _tenant.Organization, firstAdministrator = _tenant.Administrator, administratorRole = "Administrator",
        }, CancellationToken.None).ConfigureAwait(false);
        if (_state.Last.Status != 201)
            return;

        using var made = _state.Last.Json();
        _tenant.Second = made.RootElement.GetProperty("id").GetGuid();
    }

    [Then("the tenant's default organization has the roles of the global tenant's default organization")]
    public Task DefaultHasTheRoles() => HasTheGlobalRoles(_tenant.Organization);

    [Then("the second organization has the roles of the global tenant's default organization")]
    public Task SecondHasTheRoles() => HasTheGlobalRoles(_tenant.Second);

    [Then("the global tenant's default organization has the roles it had")]
    public async Task GlobalRolesUnchanged() => (await GlobalRoles().ConfigureAwait(false)).ShouldBe(_tenant.GlobalRoles);

    private async Task HasTheGlobalRoles(Guid organization)
    {
        var roles = await NewTenantCalls.Roles(_state, _tenant.Token, organization, CancellationToken.None).ConfigureAwait(false);
        roles.ShouldNotBeEmpty();
        roles.ShouldBe(await GlobalRoles().ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<string>> GlobalRoles() => await NewTenantCalls.Roles(
        _state,
        NewTenantCalls.AdministratorToken,
        await NewTenantCalls.DefaultOrganization(_state, NewTenantCalls.AdministratorToken, CancellationToken.None).ConfigureAwait(false),
        CancellationToken.None).ConfigureAwait(false);
}
