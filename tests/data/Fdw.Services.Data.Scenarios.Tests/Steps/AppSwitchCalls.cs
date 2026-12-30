using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the switch steps and their after-scenario hook share (FDW-10296): the apps of the scenarios' tenant and of its organization.</summary>
internal static class AppSwitchCalls
{
    private const string Routes = "/api/v1";
    private const string TenantVariable = "FDW_SCENARIO_TENANT";

    /// <summary>Asks for an app to be switched on or off; <paramref name="enabled"/> null sends a body that does not say which.</summary>
    internal static async Task<Answer> Set(
        ScenarioState state, Permission person, AppHolder holder, string app, bool? enabled, CancellationToken cancellationToken) =>
        await state.SendAsAsync(
            person, HttpMethod.Patch, $"{await Route(state, holder, cancellationToken).ConfigureAwait(false)}/{Uri.EscapeDataString(app)}",
            enabled is { } stated ? JsonSerializer.Serialize(new { enabled = stated }) : "{}", cancellationToken).ConfigureAwait(false);

    /// <summary>Reads whether an app is on, by its name; null when the answer does not hold the app.</summary>
    internal static async Task<bool?> IsOn(ScenarioState state, AppHolder holder, string app, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.TenantAdministrator, HttpMethod.Get, await Route(state, holder, cancellationToken).ConfigureAwait(false), null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.EnumerateArray()
            .Where(row => string.Equals(row.GetProperty("name").GetString(), app, StringComparison.Ordinal))
            .Select(row => (bool?)row.GetProperty("enabled").GetBoolean())
            .SingleOrDefault();
    }

    /// <summary>Reads whether the tenant administrator's own apps, the ones the console's drop-down lists, hold an app.</summary>
    internal static async Task<bool> IsOwn(ScenarioState state, string app, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.TenantAdministrator, HttpMethod.Get, $"{Routes}/users/me/apps", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.EnumerateArray().Any(row => string.Equals(row.GetProperty("name").GetString(), app, StringComparison.Ordinal));
    }

    private static async Task<string> Route(ScenarioState state, AppHolder holder, CancellationToken cancellationToken) =>
        holder == AppHolder.Tenant
            ? $"{Routes}/tenants/{await TenantId(state, cancellationToken).ConfigureAwait(false):D}/apps"
            : $"{Routes}/organizations/{await DomainListCalls.OrganizationId(state, cancellationToken).ConfigureAwait(false):D}/apps";

    internal static async Task<Guid> TenantId(ScenarioState state, CancellationToken cancellationToken)
    {
        var slug = ScenarioHost.Required(TenantVariable);
        var answer = await state.SendAsAsync(Permission.TenantAdministrator, HttpMethod.Get, $"{Routes}/tenants", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.EnumerateArray()
            .Where(tenant => string.Equals(tenant.GetProperty("slug").GetString(), slug, StringComparison.Ordinal))
            .Select(tenant => tenant.GetProperty("id").GetGuid())
            .ToArray()
            .ShouldHaveSingleItem(answer.Body);
    }
}
