using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Disables and deletes the tenant a scenario made (FDW-10579), whatever its outcome.</summary>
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
    public async Task RemoveTheTenant()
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
}
