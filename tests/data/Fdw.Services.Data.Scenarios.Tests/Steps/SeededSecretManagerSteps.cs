using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of the secret managers the platform seeded (FDW-9246, Release-Supervisor's ruling): rows of the system tenant, which a platform administrator's
/// routes read and write in the platform's scope and which no other caller reaches. The fixture thing of the secret manager list is a seeded MsSql manager.
/// </summary>
[Binding]
internal sealed class SeededSecretManagerSteps
{
    private const string TimeoutSetting = "CommandTimeoutSeconds";

    // A timeout the change states when the stored manager states none: long enough that no read of a secret is cut short by the change.
    private const int TimeoutWhenNoneIsStored = 600;

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;
    private string? _changedId;
    private int? _changedTimeout;

    public SeededSecretManagerSteps(ScenarioState state, DomainListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [When("a tenant administrator lists the {string} list")]
    public async Task ListAsTenantAdministrator(string list)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.List(_state, Permission.TenantAdministrator, _lists.Searched, CancellationToken.None).ConfigureAwait(false);
    }

    [When("a tenant administrator reads the fixture thing of the {string} list by its name")]
    public async Task ReadAsTenantAdministrator(string list) =>
        _state.Last = await Read(Permission.TenantAdministrator, DomainList.Of(list)).ConfigureAwait(false);

    // The change raises the stored command timeout by one second, or states a long one when none is stored, so every run writes a new version and no run
    // shortens a timeout the platform's reads of secrets rely on.
    [When("the platform administrator changes the command timeout of the fixture thing of the {string} list")]
    public async Task ChangeTimeout(string list)
    {
        var domain = DomainList.Of(list);
        var before = await Read(Permission.Secrets, domain).ConfigureAwait(false);
        before.Status.ShouldBe(200, before.Body);

        using (var stored = before.Json())
        {
            _changedId = Property(stored.RootElement, "id").ToString();
            _changedTimeout = Setting(stored.RootElement) is { ValueKind: JsonValueKind.Number } timeout ? timeout.GetInt32() + 1 : TimeoutWhenNoneIsStored;
        }

        var body = new JsonObject { ["configuration"] = new JsonObject { [TimeoutSetting] = _changedTimeout } };
        _state.Last = await _state.SendAsAsync(Permission.Secrets, HttpMethod.Patch, ByName(domain), body.ToJsonString(), CancellationToken.None).ConfigureAwait(false);
    }

    [Then("the fixture thing of the {string} list, read by its name, keeps its id and shows the changed command timeout")]
    public async Task ShowsChangedTimeout(string list)
    {
        var after = await Read(Permission.Secrets, DomainList.Of(list)).ConfigureAwait(false);
        after.Status.ShouldBe(200, after.Body);

        using var read = after.Json();
        Property(read.RootElement, "id").ToString().ShouldBe(_changedId ?? throw new InvalidOperationException("The scenario checks a change it never made."), after.Body);
        (Setting(read.RootElement) ?? throw new InvalidOperationException($"The manager's settings state no {TimeoutSetting}: {after.Body}")).GetInt32().ShouldBe(_changedTimeout!.Value, after.Body);
    }

    private Task<Answer> Read(Permission person, DomainList list) =>
        _state.SendAsAsync(person, HttpMethod.Get, ByName(list), null, CancellationToken.None);

    private string ByName(DomainList list) => $"{list.Route}/{Uri.EscapeDataString(_lists.StoredName)}";

    private static JsonElement? Setting(JsonElement manager) =>
        Property(manager, "configuration").EnumerateObject()
            .Where(member => string.Equals(member.Name, TimeoutSetting, StringComparison.OrdinalIgnoreCase))
            .Select(member => (JsonElement?)member.Value)
            .FirstOrDefault();

    private static JsonElement Property(JsonElement element, string name) =>
        element.EnumerateObject().Where(member => string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)).Select(member => member.Value).FirstOrDefault() is
            { ValueKind: not JsonValueKind.Undefined } found
            ? found
            : throw new InvalidOperationException($"The answer states no '{name}': {element}");
}
