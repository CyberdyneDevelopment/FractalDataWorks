using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the scenarios about a new tenant make.</summary>
internal static class NewTenantCalls
{
    /// <summary>The platform administrator: the seeded Admin role in the global tenant.</summary>
    internal const Permission Administrator = Permission.Secrets;

    private const string Routes = "/api/v1";
    private const string AdministratorRole = "Admin";

    internal static string AdministratorToken => ScenarioHost.Required(ScenarioHost.TokenVariable(Administrator));

    // The first administrator is a member of the tenant, and disabling the tenant ends its members' sign-ins (FDW-8406): never a person other scenarios use.
    internal static async Task<Guid> MakeTenant(ScenarioState state, string name, Guid firstAdministrator, CancellationToken cancellationToken)
    {
        var answer = await Send(state, AdministratorToken, HttpMethod.Post, "/tenants", new
        {
            name, slug = name, implementation = "Normal", organizationSlug = "main", firstAdministrator, administratorRole = AdministratorRole,
        }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        using var made = answer.Json();
        return made.RootElement.GetProperty("id").GetGuid();
    }

    // The answer holds a token, so a failed check shows the status only.
    internal static async Task<string> SwitchTo(ScenarioState state, string token, Guid tenant, CancellationToken cancellationToken)
    {
        var answer = await Send(state, token, HttpMethod.Post, "/tenants/switch", new { tenantId = tenant }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200);
        using var switched = answer.Json();
        return switched.RootElement.GetProperty("accessToken").GetString().ShouldNotBeNull();
    }

    // The list holds the organizations of the tenant the token acts in only.
    internal static async Task<Guid> DefaultOrganization(ScenarioState state, string token, CancellationToken cancellationToken)
    {
        var answer = await Send(state, token, HttpMethod.Get, "/organizations?skip=0&take=100", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var page = answer.Json();
        return page.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("isDefault").GetBoolean())
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray()
            .ShouldHaveSingleItem(answer.Body);
    }

    internal static async Task<IReadOnlyList<string>> Roles(ScenarioState state, string token, Guid organization, CancellationToken cancellationToken)
    {
        var answer = await Send(state, token, HttpMethod.Get, $"/organizations/{organization:D}/roles", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var read = answer.Json();
        return [.. RolesOf(read.RootElement).Select(Text).Order(StringComparer.Ordinal)];
    }

    internal static Task<Answer> Send(ScenarioState state, string token, HttpMethod method, string route, object? body, CancellationToken cancellationToken) =>
        state.SendWithTokenAsync(token, method, $"{Routes}{route}", body is null ? null : JsonSerializer.Serialize(body), cancellationToken);

    private static JsonElement.ArrayEnumerator RolesOf(JsonElement answer) => answer.GetProperty("roles").EnumerateArray();

    private static string Text(JsonElement role) => string.Concat(
        role.GetProperty("name").GetString(), ": ",
        string.Join(", ", role.GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString()).Order(StringComparer.Ordinal)));
}
