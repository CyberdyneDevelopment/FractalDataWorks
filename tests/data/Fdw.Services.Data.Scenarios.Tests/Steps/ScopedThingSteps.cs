using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of AppAndOrganizationScopes.feature (FDW-10001): a data set, a connection or a pipeline put in an app and taken out, the lists narrowed to an app and to an
/// organization, and a connection given to an organization and back to its tenant.
/// </summary>
[Binding]
internal sealed class ScopedThingSteps
{
    private const string Kinds = "(data set|connection|pipeline)";

    // No organization has it: an id made for the run.
    private static readonly Guid s_nobody = Guid.NewGuid();

    private readonly ScenarioState _state;
    private readonly ScopedThingState _scoped;

    public ScopedThingSteps(ScenarioState state, ScopedThingState scoped)
    {
        _state = state;
        _scoped = scoped;
    }

    [Given($"^a {Kinds} of the scenario$")]
    public async Task Made(string kind) =>
        _scoped.Made = await ScopedThingCalls.Make(_state, ScopedKind.Of(kind), NewName(), null, CancellationToken.None).ConfigureAwait(false);

    [Given($"^a {Kinds} of the scenario made in the scenario organization$")]
    public async Task MadeInOrganization(string kind) =>
        _scoped.Made = await ScopedThingCalls.Make(_state, ScopedKind.Of(kind), NewName(), await Organization().ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);

    [When($"^the {Kinds} is deleted and made again under its name$")]
    public async Task MadeAgain(string kind)
    {
        var first = Thing(kind);
        await ScopedThingCalls.Remove(_state, first, CancellationToken.None).ConfigureAwait(false);
        _scoped.Made = null;
        _scoped.Made = await ScopedThingCalls.Make(_state, first.Kind, first.Name, null, CancellationToken.None).ConfigureAwait(false);
    }

    [Given($"^the {Kinds} is put in the app \"([^\"]*)\"$")]
    [When($"^the {Kinds} is put in the app \"([^\"]*)\"$")]
    public async Task PutIn(string kind, string app) => await Switched(Thing(kind), app, true).ConfigureAwait(false);

    [When($"^the {Kinds} is taken out of the app \"([^\"]*)\"$")]
    public async Task TakenOut(string kind, string app) => await Switched(Thing(kind), app, false).ConfigureAwait(false);

    [When($"^the {Kinds} is asked into the app \"([^\"]*)\"$")]
    public async Task AskedInto(string kind, string app)
    {
        var thing = Thing(kind);
        _state.Last = await ScopedThingCalls.SetApp(_state, thing.Kind.Person, thing, app, true, CancellationToken.None).ConfigureAwait(false);
    }

    [When($"^the {Kinds} is sent to the app \"([^\"]*)\" with no word on whether it goes in or out$")]
    public async Task SentWithoutWord(string kind, string app)
    {
        var thing = Thing(kind);
        _state.Last = await ScopedThingCalls.SetApp(_state, thing.Kind.Person, thing, app, null, CancellationToken.None).ConfigureAwait(false);
    }

    [When($"^a person who may not change a {Kinds} asks it into the app \"([^\"]*)\"$")]
    public async Task AskedByAnother(string kind, string app) =>
        _state.Last = await ScopedThingCalls.SetApp(_state, Permission.Read, Thing(kind), app, true, CancellationToken.None).ConfigureAwait(false);

    [When($"^the apps of a {Kinds} that is not there are asked for$")]
    public async Task AppsOfNothing(string kind) =>
        _state.Last = await ScopedThingCalls.Apps(_state, ScopedKind.Of(kind), NewName(), CancellationToken.None).ConfigureAwait(false);

    [When($"^the list of the {Kinds} kind is asked for the app \"([^\"]*)\"$")]
    public async Task ListedForApp(string kind, string app) =>
        _state.Last = await ScopedThingCalls.List(_state, ScopedKind.Of(kind), InApp(app), CancellationToken.None).ConfigureAwait(false);

    [When($"^the list of the {Kinds} kind is asked for the organization \"([^\"]*)\"$")]
    public async Task ListedForOrganization(string kind, string organization) =>
        _state.Last = await ScopedThingCalls.List(_state, ScopedKind.Of(kind), InOrganization(organization), CancellationToken.None).ConfigureAwait(false);

    [Then($"^the {Kinds} is in no app$")]
    public async Task InNoApp(string kind)
    {
        var apps = await Apps(kind).ConfigureAwait(false);
        if (apps.Count > 0 && Thing(kind).Kind.ListedByAnotherHost)
        {
            // The ETL host makes and deletes a pipeline, and the API host answers its apps: until its cache-change poll it can still find the deleted pipeline under the name.
            await Task.Delay(ScopedThingCalls.Settle(), CancellationToken.None).ConfigureAwait(false);
            apps = await Apps(kind).ConfigureAwait(false);
        }

        apps.ShouldBeEmpty();
    }

    [Then($"^the {Kinds} is in the app \"([^\"]*)\" only$")]
    public async Task InOneApp(string kind, string app) => (await Apps(kind).ConfigureAwait(false)).ShouldBe([app]);

    [Then($"^the list of the app \"([^\"]*)\" (holds|does not hold) the {Kinds}$")]
    public async Task AppListHolds(string app, string holds, string kind) => await Listed(kind, InApp(app), holds).ConfigureAwait(false);

    [Then($"^the list of the scenario organization (holds|does not hold) the {Kinds}$")]
    public async Task OrganizationListHolds(string holds, string kind) =>
        await Listed(kind, InOrganization((await Organization().ConfigureAwait(false)).ToString("D")), holds).ConfigureAwait(false);

    [Then($"^the list of the scenario organization and the app \"([^\"]*)\" (holds|does not hold) the {Kinds}$")]
    public async Task BothListHolds(string app, string holds, string kind) =>
        await Listed(kind, InBoth((await Organization().ConfigureAwait(false)).ToString("D"), app), holds).ConfigureAwait(false);

    [Then($"^the list of an organization that holds nothing does not hold the {Kinds}$")]
    public async Task NobodysListLeavesOut(string kind) => await Listed(kind, InOrganization(s_nobody.ToString("D")), "does not hold").ConfigureAwait(false);

    [Then($"^the list of an organization that holds nothing and the app \"([^\"]*)\" does not hold the {Kinds}$")]
    public async Task NobodysAppListLeavesOut(string app, string kind) =>
        await Listed(kind, InBoth(s_nobody.ToString("D"), app), "does not hold").ConfigureAwait(false);

    [When("^the connection is given to the scenario organization$")]
    public async Task GivenToOrganization() => await Move(Permission.Configure, new { organizationId = await Organization().ConfigureAwait(false) }).ConfigureAwait(false);

    [When("^the connection is given to an organization that is not there$")]
    public async Task GivenToNobody() => await Move(Permission.Configure, new { organizationId = s_nobody }).ConfigureAwait(false);

    [When("^a person who may not change a connection gives it to the scenario organization$")]
    public async Task GivenByAnother() => await Move(Permission.Read, new { organizationId = await Organization().ConfigureAwait(false) }).ConfigureAwait(false);

    [When("^the connection is given back to its whole tenant$")]
    public async Task GivenBack() => await Move(Permission.Configure, new { wholeTenant = true }).ConfigureAwait(false);

    [When("^the connection's move states nothing$")]
    public async Task MoveStatesNothing() => await Move(Permission.Configure, new { }).ConfigureAwait(false);

    [When("^the connection's move states both the scenario organization and the whole tenant$")]
    public async Task MoveStatesBoth() =>
        await Move(Permission.Configure, new { organizationId = await Organization().ConfigureAwait(false), wholeTenant = true }).ConfigureAwait(false);

    [Then("^the connection is the scenario organization's$")]
    public async Task IsOrganizations() => (await OwningOrganization().ConfigureAwait(false)).ShouldBe(await Organization().ConfigureAwait(false));

    [Then("^the connection is no organization's$")]
    public async Task IsNobodys() => (await OwningOrganization().ConfigureAwait(false)).ShouldBeNull();

    private static string NewName() => $"ScenarioScoped{Guid.NewGuid():N}"[..30];

    private static Dictionary<string, string> InApp(string app) => new(StringComparer.Ordinal) { ["app"] = app };

    private static Dictionary<string, string> InOrganization(string organization) => new(StringComparer.Ordinal) { ["organizationId"] = organization };

    private static Dictionary<string, string> InBoth(string organization, string app) =>
        new(StringComparer.Ordinal) { ["organizationId"] = organization, ["app"] = app };

    private Task<Guid> Organization() => DomainListCalls.OrganizationId(_state, CancellationToken.None);

    // The scenario's one thing, which is of the kind the step says.
    private ScopedThing Thing(string kind)
    {
        _scoped.Thing.Kind.Word.ShouldBe(kind);
        return _scoped.Thing;
    }

    private Task Listed(string kind, Dictionary<string, string> selections, string holds) =>
        ScopedThingCalls.ShouldList(_state, Thing(kind), selections, string.Equals(holds, "holds", StringComparison.Ordinal), CancellationToken.None);

    // The route answers the apps the thing is in afterwards, so the answer itself is checked and not only the read that follows.
    private async Task Switched(ScopedThing thing, string app, bool enabled)
    {
        var answer = await ScopedThingCalls.SetApp(_state, thing.Kind.Person, thing, app, enabled, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        json.RootElement.GetArrayLength().ShouldBe(enabled ? 1 : 0, answer.Body);
    }

    private async Task<List<string?>> Apps(string kind)
    {
        var thing = Thing(kind);
        var answer = await ScopedThingCalls.Apps(_state, thing.Kind, thing.Name, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return [.. json.RootElement.EnumerateArray().Select(app => app.GetProperty("name").GetString())];
    }

    private async Task Move(Permission person, object body)
    {
        var thing = Thing("connection");
        _state.Last = await _state.SendAsAsync(
            person, HttpMethod.Patch, $"{thing.Kind.Route}/{thing.Name}/organization", JsonSerializer.Serialize(body), CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<Guid?> OwningOrganization()
    {
        var thing = Thing("connection");
        var answer = await _state.SendAsAsync(thing.Kind.Person, HttpMethod.Get, $"{thing.Kind.Route}/{thing.Name}", null, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.TryGetProperty("organizationId", out var owner) && owner.ValueKind != JsonValueKind.Null ? owner.GetGuid() : null;
    }
}
