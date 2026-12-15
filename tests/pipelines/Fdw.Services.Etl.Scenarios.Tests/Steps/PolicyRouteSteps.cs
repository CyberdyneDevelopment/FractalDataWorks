using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of PolicyRoutes.feature (FDW-9493): the /policies routes on a running host. A policy's name carries the scenario's suffix, so the list can be narrowed
/// to what this scenario made (?q=); every policy and evaluation made is kept on the scenario state, which removes them at its end.
/// </summary>
[Binding]
internal sealed class PolicyRouteSteps(ScenarioState state)
{
    private readonly Dictionary<string, Guid> _policies = new(StringComparer.Ordinal);
    private Answer? _answered;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Answer Answered => _answered ?? throw new InvalidOperationException("The scenario reads an answer before any policy route was called.");

    [Given("a {string} policy {string}")]
    public Task GivenAPolicy(string type, string alias) => Make(alias, type, new { });

    [Given("a {string} policy {string} of the kind {string}")]
    public Task GivenAPolicyOfTheKind(string type, string alias, string kind) =>
        Make(alias, type, string.Equals(type, "HoldNewRuns", StringComparison.Ordinal) ? new { holdKind = kind } : new { pauseKind = kind });

    [When("the policy {string} is read")]
    public async Task WhenThePolicyIsRead(string alias) =>
        _answered = await state.SendAsync(HttpMethod.Get, $"/policies/{Id(alias)}", null, Cancel).ConfigureAwait(false);

    [When("the policy {string} is changed to pause for {int} minutes")]
    public async Task WhenThePolicyPausesFor(string alias, int minutes) =>
        _answered = await state.SendAsync(
            HttpMethod.Patch, $"/policies/{Id(alias)}", Body(alias, "PauseSchedule", new { pauseKind = "ForDuration", pauseMinutes = minutes }), Cancel).ConfigureAwait(false);

    [When("the policy {string} is changed to the type {string}")]
    public async Task WhenThePolicyChangesType(string alias, string type) =>
        _answered = await state.SendAsync(HttpMethod.Patch, $"/policies/{Id(alias)}", Body(alias, type, new { }), Cancel).ConfigureAwait(false);

    [When("the policy types are read")]
    public async Task WhenTheTypesAreRead() =>
        _answered = await state.ExpectAsync(HttpMethod.Get, "/policies/types", null, [200], Cancel).ConfigureAwait(false);

    [When("the scenario's policies are listed for the evaluation type {string}")]
    public async Task WhenListedForTheEvaluationType(string evaluationType) =>
        _answered = await state.ExpectAsync(
            HttpMethod.Get, $"/policies?forEvaluationType={evaluationType}&q={state.Suffix}&take=100", null, [200], Cancel).ConfigureAwait(false);

    [Given("an evaluation {string} of the type {string} is made whose rule fires the policy {string}")]
    [When("an evaluation {string} of the type {string} is made whose rule fires the policy {string}")]
    public async Task AnEvaluationFiresThePolicy(string alias, string type, string policy)
    {
        var name = $"scn-{alias}-{state.Suffix}";
        _answered = await state.SendAsync(
            HttpMethod.Post, "/evaluations",
            ScenarioBodies.Evaluation(
                name, type, new { outcomes = new[] { "Failed" } }, ScenarioBodies.Condition("consecutiveFailures", "Equal", 3), Id(policy)),
            Cancel).ConfigureAwait(false);
        if (_answered.Status is 200 or 201)
        {
            state.Evaluations[alias] = name;
        }
    }

    [When("the usages of the policy {string} are read")]
    public async Task WhenTheUsagesAreRead(string alias) =>
        _answered = await state.ExpectAsync(HttpMethod.Get, $"/policies/{Id(alias)}/usages", null, [200], Cancel).ConfigureAwait(false);

    [When("the policy {string} is deleted")]
    public async Task WhenThePolicyIsDeleted(string alias)
    {
        _answered = await state.SendAsync(HttpMethod.Delete, $"/policies/{Id(alias)}", null, Cancel).ConfigureAwait(false);
        if (_answered.Status is 200 or 204)
        {
            state.Policies.Remove(Id(alias));
        }
    }

    [When("the holds of the policy {string} are released")]
    public async Task WhenTheHoldsAreReleased(string alias) =>
        _answered = await state.SendAsync(HttpMethod.Post, $"/policies/{Id(alias)}/release", new { }, Cancel).ConfigureAwait(false);

    [When("the open holds are read")]
    public async Task WhenTheOpenHoldsAreRead() =>
        _answered = await state.ExpectAsync(HttpMethod.Get, "/policies/holds", null, [200], Cancel).ConfigureAwait(false);

    [Then("the policy route answered {int}")]
    public void ThenTheRouteAnswered(int status) => Assert.True(Answered.Status == status, $"The route answered {Answered.Status}: {Answered.Body}");

    [Then("the policy route answered {int} with the code {string}")]
    public void ThenTheRouteAnsweredWithTheCode(int status, string code)
    {
        Assert.True(Answered.Status == status, $"The route answered {Answered.Status}: {Answered.Body}");
        Assert.Contains(code, Answered.Body, StringComparison.Ordinal);
    }

    [Then("the deletion was taken")]
    public void ThenTheDeletionWasTaken() => Assert.True(Answered.Status is 200 or 204, $"The delete answered {Answered.Status}: {Answered.Body}");

    [Then("the policy {string} reads back as type {string} with the pause kind {string} and no minutes")]
    public Task ThenItReadsBackWithNoMinutes(string alias, string type, string kind) => ReadsBack(alias, type, kind, null);

    [Then("the policy {string} reads back as type {string} with the pause kind {string} and {int} minutes")]
    public Task ThenItReadsBackWithMinutes(string alias, string type, string kind, int minutes) => ReadsBack(alias, type, kind, minutes);

    [Then("the list of the scenario's policies holds {string}")]
    public async Task ThenTheListHolds(string alias)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/policies?q={state.Suffix}&take=100", null, [200], Cancel).ConfigureAwait(false);
        Assert.Contains(Id(alias), ListedIds(answer));
    }

    [Then("the type {string} acts {string} on {string}")]
    public void ThenTheTypeActs(string type, string moment, string subjects)
    {
        using var types = Answered.Json();
        var found = types.RootElement.GetProperty("types").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), type, StringComparison.Ordinal));
        Assert.Equal(moment, found.GetProperty("actsAt").GetString());
        Assert.Equal(
            subjects.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            found.GetProperty("actsOn").EnumerateArray().Select(subject => subject.GetString()!).ToArray());
    }

    [Then("the listed policies are {string}")]
    public void ThenTheListedPoliciesAre(string aliases) =>
        Assert.Equal(
            aliases.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Id).OrderBy(id => id).ToArray(),
            ListedIds(Answered).OrderBy(id => id).ToArray());

    [Then("the policy {string} is used by rule {int} of the evaluation {string}")]
    public void ThenThePolicyIsUsedBy(string alias, int rule, string evaluation)
    {
        using var usages = Answered.Json();
        var usage = Assert.Single(usages.RootElement.GetProperty("usages").EnumerateArray());
        Assert.Equal(state.Evaluation(evaluation), usage.GetProperty("evaluationName").GetString());
        Assert.Equal(rule, usage.GetProperty("ruleNumber").GetInt32());
    }

    [Then("the release ended {int} holds")]
    public void ThenTheReleaseEnded(int count)
    {
        using var released = Answered.Json();
        Assert.Equal(count, released.RootElement.GetProperty("released").GetInt32());
    }

    [Then("no open hold is of the policy {string}")]
    public void ThenNoOpenHoldIsOfThePolicy(string alias)
    {
        using var holds = Answered.Json();
        Assert.DoesNotContain(Id(alias), holds.RootElement.GetProperty("holds").EnumerateArray().Select(hold => hold.GetProperty("policyId").GetGuid()));
    }

    private Guid Id(string alias) =>
        _policies.TryGetValue(alias, out var id) ? id : throw new InvalidOperationException($"The scenario made no policy '{alias}'.");

    private object Body(string alias, string type, object configuration) =>
        new { id = Id(alias), name = $"scn-{alias}-{state.Suffix}", type, configuration };

    // A policy is made through POST /policies, which answers it with its Id; it is kept for the scenario's end before anything else is asked.
    private async Task Make(string alias, string type, object configuration)
    {
        var answer = await state.ExpectAsync(
            HttpMethod.Post, "/policies", new { name = $"scn-{alias}-{state.Suffix}", type, configuration }, [201], Cancel).ConfigureAwait(false);
        using var created = answer.Json();
        var id = created.RootElement.GetProperty("id").GetGuid();
        state.Policies.Add(id);
        _policies[alias] = id;
    }

    private async Task ReadsBack(string alias, string type, string kind, int? minutes)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/policies/{Id(alias)}", null, [200], Cancel).ConfigureAwait(false);
        using var read = answer.Json();
        var configuration = read.RootElement.GetProperty("configuration");
        Assert.Equal(type, read.RootElement.GetProperty("type").GetString());
        Assert.Equal(kind, configuration.GetProperty("pauseKind").GetString());
        var stated = configuration.GetProperty("pauseMinutes");
        Assert.Equal(minutes, stated.ValueKind == JsonValueKind.Null ? null : stated.GetInt32());
    }

    private static Guid[] ListedIds(Answer answer)
    {
        using var page = answer.Json();
        return [.. page.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];
    }
}
