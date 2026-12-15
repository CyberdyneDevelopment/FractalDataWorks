using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of EvaluationRoutes.feature (FDW-9546, FDW-9548): the /evaluations routes on a running host, over the typed configuration of the PipelineRun type
/// (<c>{"outcomes":[...]}</c>) and rules on its consecutive failures. Every evaluation, attachment and policy made is kept on the scenario state, which removes
/// them at its end; one the scenario deletes itself is taken off it.
/// </summary>
[Binding]
internal sealed class EvaluationRouteSteps(ScenarioState state)
{
    private const string OtherTenant = "FDW_SCENARIO_TOKEN_OTHER_TENANT";
    private const string EvaluationsReader = "FDW_SCENARIO_TOKEN_EVALUATIONS_READ";

    private Guid? _policy;
    private Answer? _answered;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Guid Policy => _policy ?? throw new InvalidOperationException("The scenario makes an evaluation before the policy its rules fire.");

    private Answer Answered => _answered ?? throw new InvalidOperationException("The scenario reads an answer before any evaluation route was called.");

    private string Named(string alias) => $"scn-{alias}-{state.Suffix}";

    private static string[] Listed(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static int[] Counts(string text) => [.. Listed(text).Select(count => int.Parse(count, CultureInfo.InvariantCulture))];

    private object Body(string alias, string type, object configuration, IEnumerable<object> criteria) => new
    {
        name = Named(alias),
        type,
        isEnabled = true,
        firesOnEntry = false,
        configuration,
        rules = criteria.Select(rule => new { criteria = rule, policyId = Policy }).ToArray(),
    };

    private object PipelineRunBody(string alias, string outcomes, string failures) =>
        Body(alias, "PipelineRun", new { outcomes = Listed(outcomes) }, Counts(failures).Select(count => ScenarioBodies.Condition("consecutiveFailures", "GreaterThanOrEqual", count)));

    // A made evaluation is kept for the scenario's end before anything else is asked.
    private async Task Make(string alias, object body)
    {
        _answered = await state.SendAsync(HttpMethod.Post, "/evaluations", body, Cancel).ConfigureAwait(false);
        if (_answered.Status is 200 or 201)
        {
            state.Evaluations[alias] = Named(alias);
        }
    }

    private async Task<JsonDocument> Read(string alias)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/evaluations/{state.Evaluation(alias)}", null, [200], Cancel).ConfigureAwait(false);
        return answer.Json();
    }

    // The evaluation's Id, from the page of the scenario's evaluations.
    private async Task<Guid> Id(string alias)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/evaluations?q={state.Suffix}&take=100", null, [200], Cancel).ConfigureAwait(false);
        using var page = answer.Json();
        return page.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), state.Evaluation(alias), StringComparison.Ordinal))
            .GetProperty("id").GetGuid();
    }

    private async Task Attach(string alias, Subject subject)
    {
        _answered = await state.SendAsync(HttpMethod.Post, $"/evaluations/{state.Evaluation(alias)}/subjects/{subject.Kind}/{subject.Id}", new { }, Cancel)
            .ConfigureAwait(false);
        if (_answered.Status is 200 or 204)
        {
            state.Attachments.Add(new Attachment(state.Evaluation(alias), subject));
        }
    }

    private async Task<bool> ReadsEnabled(string alias)
    {
        using var read = await Read(alias).ConfigureAwait(false);
        return read.RootElement.GetProperty("isEnabled").GetBoolean();
    }

    [Given("a {string} policy that the scenario's rules fire")]
    public async Task GivenAPolicy(string type)
    {
        var answer = await state.ExpectAsync(HttpMethod.Post, "/policies", new { name = $"scn-rules-{state.Suffix}", type, configuration = new { } }, [201], Cancel)
            .ConfigureAwait(false);
        using var created = answer.Json();
        _policy = created.RootElement.GetProperty("id").GetGuid();
        state.Policies.Add(Policy);
    }

    [Given(@"^the evaluation ""([^""]+)"" of the type ""([^""]+)"" is made counting ""([^""]+)"" with rules at ([\d, ]+) failures in a row$")]
    public async Task GivenAnEvaluation(string alias, string type, string outcomes, string failures)
    {
        Assert.Equal("PipelineRun", type);
        await Make(alias, PipelineRunBody(alias, outcomes, failures)).ConfigureAwait(false);
        Assert.True(Answered.Status is 200 or 201, $"The evaluation was not made: {Answered.Status}: {Answered.Body}");
    }

    // Why the counts are written bare in the feature (3, 5): a cucumber expression reads them as text up to "failures".
    [When(@"^the evaluation ""([^""]+)"" of the type ""([^""]+)"" is made counting ""([^""]+)"" with rules at ([\d, ]+) failures in a row$")]
    public async Task WhenAnEvaluationIsMade(string alias, string type, string outcomes, string failures)
    {
        Assert.Equal("PipelineRun", type);
        await Make(alias, PipelineRunBody(alias, outcomes, failures)).ConfigureAwait(false);
    }

    [When("the evaluation {string} of the type {string} is made with the configuration:")]
    public async Task WhenAnEvaluationIsMadeWithTheConfiguration(string alias, string type, string configuration)
    {
        using var stated = JsonDocument.Parse(configuration);
        await Make(alias, Body(alias, type, stated.RootElement.Clone(), [ScenarioBodies.Condition("consecutiveFailures", "GreaterThanOrEqual", 3)])).ConfigureAwait(false);
    }

    [Given(@"^the evaluation ""([^""]+)"" of the type ""([^""]+)"" is made with a rule on ""([^""]+)"" Equal (.+) and the configuration:$")]
    public async Task GivenAnEvaluationIsMadeWithARuleAndTheConfiguration(string alias, string type, string field, string value, string configuration)
    {
        await WhenAnEvaluationIsMadeWithARuleAndTheConfiguration(alias, type, field, value, configuration).ConfigureAwait(false);
        Assert.True(Answered.Status is 200 or 201, $"The evaluation was not made: {Answered.Status}: {Answered.Body}");
    }

    // FDW-9500: the rule's value is JSON as the feature states it ("After", false), so a Text field and a Flag field are each compared with a value of their own kind.
    [When(@"^the evaluation ""([^""]+)"" of the type ""([^""]+)"" is made with a rule on ""([^""]+)"" Equal (.+) and the configuration:$")]
    public async Task WhenAnEvaluationIsMadeWithARuleAndTheConfiguration(string alias, string type, string field, string value, string configuration)
    {
        using var stated = JsonDocument.Parse(configuration);
        using var compared = JsonDocument.Parse(value);
        await Make(alias, Body(alias, type, stated.RootElement.Clone(), [ScenarioBodies.Condition(field, "Equal", compared.RootElement.Clone())])).ConfigureAwait(false);
    }

    // FDW-9502: an ExecutionMonitor states the Id of the DateWindow evaluation it watches, which only the scenario's own evaluation knows; the step puts it in the configuration.
    [When(@"^the evaluation ""([^""]+)"" watching the window ""([^""]+)"" is made with a rule on ""([^""]+)"" Equal (.+) and the configuration:$")]
    public async Task WhenAnEvaluationWatchingAWindowIsMade(string alias, string window, string field, string value, string configuration) =>
        await MakeWatching(alias, await Id(window).ConfigureAwait(false), field, value, configuration).ConfigureAwait(false);

    [When(@"^the evaluation ""([^""]+)"" watching a window that was never made is made with a rule on ""([^""]+)"" Equal (.+) and the configuration:$")]
    public Task WhenAnEvaluationWatchingNoWindowIsMade(string alias, string field, string value, string configuration) =>
        MakeWatching(alias, Guid.NewGuid(), field, value, configuration);

    private async Task MakeWatching(string alias, Guid window, string field, string value, string configuration)
    {
        using var stated = JsonDocument.Parse(configuration);
        using var compared = JsonDocument.Parse(value);
        var members = stated.RootElement.EnumerateObject().ToDictionary(member => member.Name, member => (object)member.Value.Clone(), StringComparer.Ordinal);
        members["windowEvaluationId"] = window;
        await Make(alias, Body(alias, "ExecutionMonitor", members, [ScenarioBodies.Condition(field, "Equal", compared.RootElement.Clone())])).ConfigureAwait(false);
    }

    [When(@"^the evaluation ""([^""]+)"" is replaced counting ""([^""]+)"" with rules at ([\d, ]+) failures in a row$")]
    public async Task WhenTheEvaluationIsReplaced(string alias, string outcomes, string failures) =>
        _answered = await state.SendAsync(HttpMethod.Patch, $"/evaluations/{state.Evaluation(alias)}", PipelineRunBody(alias, outcomes, failures), Cancel)
            .ConfigureAwait(false);

    [When("the evaluation {string} is replaced by a {string} evaluation")]
    public async Task WhenTheEvaluationIsReplacedByAnotherType(string alias, string type) =>
        _answered = await state.SendAsync(
            HttpMethod.Patch, $"/evaluations/{state.Evaluation(alias)}", Body(alias, type, new { }, [ScenarioBodies.Condition("rowsOut", "LessThan", 2)]), Cancel)
            .ConfigureAwait(false);

    [When("the evaluation {string} is deleted")]
    public async Task WhenTheEvaluationIsDeleted(string alias)
    {
        _answered = await state.SendAsync(HttpMethod.Delete, $"/evaluations/{state.Evaluation(alias)}", null, Cancel).ConfigureAwait(false);
        Assert.True(Answered.Status is 200 or 204, $"The delete answered {Answered.Status}: {Answered.Body}");
        state.Evaluations.Remove(alias);
    }

    [When("the kinds of subject are read")]
    public async Task WhenTheKindsAreRead() =>
        _answered = await state.ExpectAsync(HttpMethod.Get, "/evaluations/subject-kinds", null, [200], Cancel).ConfigureAwait(false);

    [When("the evaluation {string} is turned off")]
    public async Task WhenTheEvaluationIsTurnedOff(string alias) =>
        _answered = await state.SendAsync(HttpMethod.Patch, $"/evaluations/{await Id(alias).ConfigureAwait(false)}/enabled", new { isEnabled = false }, Cancel)
            .ConfigureAwait(false);

    // Why a person of the same tenant (FDW-9589): one of another tenant differs in its tenant too, so its 403 would hold with the grant check missing.
    [When("a person of the same tenant who may only read evaluations turns the evaluation {string} off")]
    public async Task WhenAReaderTurnsItOff(string alias) =>
        _answered = await state.SendAsync(
            HttpMethod.Patch, $"/evaluations/{await Id(alias).ConfigureAwait(false)}/enabled", new { isEnabled = false }, Cancel, EvaluationsReader).ConfigureAwait(false);

    [When("the evaluation {string} is attached to the component {string}")]
    public Task WhenAttachedToTheComponent(string alias, string component) => Attach(alias, state.Component(component));

    [When("the evaluation {string} is attached to the pipeline")]
    public Task WhenAttachedToThePipeline(string alias) => Attach(alias, state.RunPipeline);

    [Then("the evaluation route answered {int}")]
    public void ThenTheRouteAnswered(int status) => Assert.True(Answered.Status == status, $"The route answered {Answered.Status}: {Answered.Body}");

    [Then("the evaluation route answered {int} with the code {string}")]
    public void ThenTheRouteAnsweredWithTheCode(int status, string code)
    {
        Assert.True(Answered.Status == status, $"The route answered {Answered.Status}: {Answered.Body}");
        Assert.Contains(code, Answered.Body, StringComparison.Ordinal);
    }

    [Then("the attachment was taken")]
    public void ThenTheAttachmentWasTaken() => Assert.True(Answered.Status is 200 or 204, $"The attach answered {Answered.Status}: {Answered.Body}");

    [Then("the answer states {string}")]
    public void ThenTheAnswerStates(string text) => Assert.Contains(text, Answered.Body, StringComparison.Ordinal);

    [Then(@"^the evaluation ""([^""]+)"" reads back counting ""([^""]+)"" with rules at ([\d, ]+) failures in a row$")]
    public async Task ThenItReadsBack(string alias, string outcomes, string failures)
    {
        using var read = await Read(alias).ConfigureAwait(false);
        var root = read.RootElement;
        Assert.Equal("PipelineRun", root.GetProperty("type").GetString());
        Assert.Equal(Listed(outcomes), root.GetProperty("configuration").GetProperty("outcomes").EnumerateArray().Select(outcome => outcome.GetString()!).ToArray());
        var rules = root.GetProperty("rules").EnumerateArray().ToList();
        Assert.All(rules, rule => Assert.Equal(Policy, rule.GetProperty("policyId").GetGuid()));
        Assert.Equal(
            Counts(failures),
            rules.Select(rule => Assert.Single(rule.GetProperty("criteria").GetProperty("nodes").EnumerateArray()))
                .Select(condition =>
                {
                    Assert.Equal("consecutiveFailures", condition.GetProperty("field").GetString());
                    return (int)condition.GetProperty("value").GetInt64();
                })
                .ToArray());
    }

    [Then(@"^the evaluation ""([^""]+)"" reads back the configuration member ""([^""]+)"" as (.+)$")]
    public async Task ThenItReadsBackTheMember(string alias, string member, string expected)
    {
        using var read = await Read(alias).ConfigureAwait(false);
        using var stated = JsonDocument.Parse(expected);
        var readMember = read.RootElement.GetProperty("configuration").GetProperty(member);
        Assert.True(JsonElement.DeepEquals(stated.RootElement, readMember), $"{member} reads back as {readMember.GetRawText()}, not {expected}");
    }

    [Then("the evaluation {string} was not made")]
    public async Task ThenTheEvaluationWasNotMade(string alias)
    {
        Assert.False(state.Evaluations.ContainsKey(alias), $"The route made {alias}: {Answered.Body}");
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/evaluations?q={state.Suffix}&take=100", null, [200], Cancel).ConfigureAwait(false);
        using var page = answer.Json();
        Assert.DoesNotContain(page.RootElement.GetProperty("items").EnumerateArray(), item => string.Equals(item.GetProperty("name").GetString(), Named(alias), StringComparison.Ordinal));
    }

    [Then("the evaluation {string} is not found, with the code {string}")]
    public async Task ThenItIsNotFound(string alias, string code)
    {
        var answer = await state.SendAsync(HttpMethod.Get, $"/evaluations/{Named(alias)}", null, Cancel).ConfigureAwait(false);
        Assert.True(answer.Status == 404, $"The read answered {answer.Status}: {answer.Body}");
        Assert.Contains(code, answer.Body, StringComparison.Ordinal);
    }

    [Then("the kind {string} lists the type {string}")]
    public void ThenTheKindLists(string kind, string type) => Assert.Contains(type, TypesOf(kind));

    [Then("the kind {string} does not list the type {string}")]
    public void ThenTheKindDoesNotList(string kind, string type) => Assert.DoesNotContain(type, TypesOf(kind));

    [Then("the evaluation {string} reads back turned off")]
    public async Task ThenItReadsBackOff(string alias) => Assert.False(await ReadsEnabled(alias).ConfigureAwait(false));

    [Then("the evaluation {string} reads back turned on")]
    public async Task ThenItReadsBackOn(string alias) => Assert.True(await ReadsEnabled(alias).ConfigureAwait(false));

    [Then("the pipeline answers the evaluation {string} with no last judgment")]
    public async Task ThenNoLastJudgment(string alias)
    {
        var subject = state.RunPipeline;
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/subjects/{subject.Kind}/{subject.Id}/evaluations", null, [200], Cancel).ConfigureAwait(false);
        using var evaluations = answer.Json();
        var attached = evaluations.RootElement.EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), state.Evaluation(alias), StringComparison.Ordinal));
        Assert.Equal(JsonValueKind.Null, attached.GetProperty("lastJudgment").ValueKind);
    }

    [Then("the pipeline answers the evaluation {string} with the last judgment {string}")]
    public Task ThenTheLastJudgmentIs(string alias, string outcome) => LastJudgment(state.RunPipeline, alias, outcome);

    [Then("the component {string} answers the evaluation {string} with the last judgment {string}")]
    public Task ThenTheComponentsLastJudgmentIs(string component, string alias, string outcome) => LastJudgment(state.Component(component), alias, outcome);

    private async Task LastJudgment(Subject subject, string alias, string outcome)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/subjects/{subject.Kind}/{subject.Id}/evaluations", null, [200], Cancel).ConfigureAwait(false);
        using var evaluations = answer.Json();
        var attached = evaluations.RootElement.EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), state.Evaluation(alias), StringComparison.Ordinal));
        Assert.Equal(outcome, attached.GetProperty("lastJudgment").GetProperty("outcome").GetString());
    }

    // Why more than one answer is taken: a person of another tenant may not see the pipeline at all (404), or sees it with none of this tenant's judgments. The person
    // holds evaluations:read, so a 403 is a grant check gone wrong and fails here (FDW-9589).
    [Then("a person of another tenant reads no last judgment of the pipeline")]
    public async Task ThenAnotherTenantReadsNone()
    {
        var subject = state.RunPipeline;
        var answer = await state.SendAsync(HttpMethod.Get, $"/subjects/{subject.Kind}/{subject.Id}/evaluations", null, Cancel, OtherTenant).ConfigureAwait(false);
        Assert.True(answer.Status is 200 or 404, $"The read answered {answer.Status}: {answer.Body}");
        if (answer.Status == 200)
        {
            using var evaluations = answer.Json();
            Assert.DoesNotContain(evaluations.RootElement.EnumerateArray(), item => item.GetProperty("lastJudgment").ValueKind != JsonValueKind.Null);
        }
    }

    private string[] TypesOf(string kind)
    {
        using var kinds = Answered.Json();
        return [.. kinds.RootElement.EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), kind, StringComparison.Ordinal))
            .GetProperty("types").EnumerateArray().Select(type => type.GetString()!)];
    }
}
