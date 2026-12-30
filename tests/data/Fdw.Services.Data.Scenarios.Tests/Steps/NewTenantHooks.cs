using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Disables and deletes the tenant a scenario made (FDW-10579), then deletes its first administrator (FDW-11063), whatever its outcome.</summary>
[Binding]
internal sealed class NewTenantHooks
{
    private readonly ScenarioState _state;
    private readonly NewTenantState _tenant;

    public NewTenantHooks(ScenarioState state, NewTenantState tenant)
    {
        _state = state;
        _tenant = tenant;
    }

    [AfterScenario]
    public async Task RemoveTheTenantAndItsAdministrator()
    {
        try
        {
            await RemoveTheTenant().ConfigureAwait(false);
        }
        finally
        {
            await RemoveTheAdministrator().ConfigureAwait(false);
        }
    }

    private async Task RemoveTheTenant()
    {
        if (_tenant.TenantId is not { } tenant)
            return;

        var disabled = await NewTenantCalls.Send(
            _state, NewTenantCalls.AdministratorToken, HttpMethod.Patch, $"/tenants/{tenant:D}", new { isActive = false }, CancellationToken.None).ConfigureAwait(false);
        disabled.Status.ShouldBe(200, disabled.Body);
        var deleted = await NewTenantCalls.Send(
            _state, NewTenantCalls.AdministratorToken, HttpMethod.Delete, $"/tenants/{tenant:D}", null, CancellationToken.None).ConfigureAwait(false);
        deleted.Status.ShouldBeOneOf([200, 204], deleted.Body);
    }

    // 404: the scenario failed before the person was made.
    private async Task RemoveTheAdministrator()
    {
        if (_tenant.Username is not { } username)
            return;

        var deleted = await FirstAdministratorCalls.Delete(_state, username, CancellationToken.None).ConfigureAwait(false);
        deleted.Status.ShouldBeOneOf([200, 204, 404], deleted.Body);
    }
}
