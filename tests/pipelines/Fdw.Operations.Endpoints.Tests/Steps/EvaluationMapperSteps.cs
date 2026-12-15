using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Operations.Endpoints.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.Steps;

/// <summary>The steps of EvaluationMapper.feature (FDW-3948, FDW-9493, FDW-9546): <see cref="EvaluationMapper"/> both ways, over a payload a scenario states.</summary>
[Binding]
internal sealed class EvaluationMapperSteps
{
    private readonly Dictionary<string, Guid> _policies = new(StringComparer.Ordinal);
    private readonly CapturingLogger _logger = new();
    private EvaluationPayload? _payload;
    private IGenericResult<IEvaluationImplementationConfiguration>? _stored;
    private IGenericResult<EvaluationPayload>? _read;

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private Guid PolicyId(string name)
    {
        if (!_policies.TryGetValue(name, out var id))
        {
            id = Guid.NewGuid();
            _policies[name] = id;
        }

        return id;
    }

    private EvaluationPayload Payload() => Assert.IsType<EvaluationPayload>(_payload);

    private IEvaluationImplementationConfiguration Stored()
    {
        var stored = Assert.IsAssignableFrom<IGenericResult<IEvaluationImplementationConfiguration>>(_stored);
        Assert.True(stored.IsSuccess, stored.CurrentMessage);
        return Assert.IsAssignableFrom<IEvaluationImplementationConfiguration>(stored.Value);
    }

    private EvaluationPayload Read()
    {
        var read = Assert.IsAssignableFrom<IGenericResult<EvaluationPayload>>(_read);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        return Assert.IsType<EvaluationPayload>(read.Value);
    }

    private EvaluationRuleConfiguration Rule() => Assert.Single(Stored().Rules);

    [Given("a {string} evaluation whose rule fires the policy {string} when:")]
    public void AnEvaluation(string type, string policy, string criteria) =>
        _payload = new EvaluationPayload
        {
            Name = "queue-too-long", Type = type, IsEnabled = true, FiresOnEntry = false,
            Rules = [new EvaluationRulePayload { Criteria = Json(criteria), PolicyId = PolicyId(policy) }],
        };

    [Given("it states no isEnabled")]
    public void ItStatesNoIsEnabled() => Payload().IsEnabled = null;

    [Given("it states no firesOnEntry")]
    public void ItStatesNoFiresOnEntry() => Payload().FiresOnEntry = null;

    [Given("nothing else is changed")]
    public static void NothingElseIsChanged()
    {
    }

    [Given("its configuration is:")]
    public void ItsConfigurationIs(string configuration) => Payload().Configuration = Json(configuration);

    [When("it is mapped to its rows")]
    public void ItIsMapped() => _stored = EvaluationMapper.ToConfiguration(Payload(), Guid.NewGuid(), _logger);

    [When("the rows are read back")]
    public void TheRowsAreReadBack() => _read = EvaluationMapper.ToPayload(Stored(), _logger);

    [Then("it is stored as a {string} evaluation of the domain {string}")]
    public void ItIsStoredAs(string type, string domain)
    {
        Assert.Equal(type, Stored().Implementation);
        Assert.Equal(domain, Stored().Domain);
    }

    [Then("it counts the outcomes {string}, each a row of its own")]
    public void ItCountsTheOutcomes(string outcomes)
    {
        var stored = Assert.IsType<PipelineRunEvaluationConfiguration>(Stored());
        Assert.Equal(outcomes, string.Join(", ", stored.Outcomes.Select(outcome => outcome.Outcome)));
        Assert.Equal(stored.Outcomes.Count, stored.Outcomes.Select(outcome => outcome.Id).Where(id => id != Guid.Empty).Distinct().Count());
    }

    [Then("the configuration reads back as:")]
    public void TheConfigurationReadsBackAs(string configuration) =>
        Assert.Equal(Json(configuration).GetRawText(), Read().Configuration.GetRawText());

    [Then("its one rule, the first, refers to the policy {string}")]
    public void ItsOneRuleRefersTo(string policy)
    {
        Assert.Equal(1, Rule().Ordinal);
        Assert.Equal(_policies[policy], Rule().PolicyId);
    }

    [Then("the rule's one group is a root {string} group holding {string} {string} {string} as an {string}")]
    public void TheRulesOneGroup(string op, string field, string comparison, string value, string dataType)
    {
        var root = Assert.Single(Rule().FilterGroups);
        Assert.Null(root.ParentGroupId);
        Assert.Equal(op, root.Operator);
        var condition = Assert.Single(root.Conditions);
        Assert.Equal((field, comparison, value, dataType), (condition.FieldName, condition.Operator, condition.Value, condition.DataType));
    }

    [Then("the rule's root group is {string} and its one child group is {string}")]
    public void TheRulesRootAndChild(string rootOperator, string childOperator)
    {
        var groups = Rule().FilterGroups;
        Assert.Equal(2, groups.Count);
        var root = Assert.Single(groups, group => group.ParentGroupId is null);
        Assert.Equal(rootOperator, root.Operator);
        Assert.Equal(childOperator, Assert.Single(groups, group => group.ParentGroupId == root.Id).Operator);
    }

    [Then("the payload is enabled and does not fire on entry")]
    public void ThePayloadIsEnabled()
    {
        Assert.True(Read().IsEnabled);
        Assert.False(Read().FiresOnEntry);
    }

    [Then("the rule refers to the policy {string}")]
    public void TheRuleRefersTo(string policy) => Assert.Equal(_policies[policy], Assert.Single(Read().Rules).PolicyId);

    [Then("the criteria are an {string} of {string} at {int}")]
    public void TheCriteriaAre(string logic, string field, int value)
    {
        var node = Assert.Single(Read().Rules).Criteria;
        Assert.Equal(logic, node.GetProperty("logic").GetString());
        var first = Assert.Single(node.GetProperty("nodes").EnumerateArray());
        Assert.Equal(field, first.GetProperty("field").GetString());
        Assert.Equal(value, first.GetProperty("value").GetInt64());
    }

    [Then("the criteria's nodes are a condition on {string} and an {string} group")]
    public void TheCriteriasNodes(string field, string logic)
    {
        var nodes = Assert.Single(Read().Rules).Criteria.GetProperty("nodes").EnumerateArray().ToList();
        Assert.Equal(2, nodes.Count);
        Assert.Equal(field, nodes[0].GetProperty("field").GetString());
        Assert.Equal(logic, nodes[1].GetProperty("logic").GetString());
    }

    [Then("it is refused, saying {string}")]
    public void ItIsRefusedSaying(string words)
    {
        var stored = Assert.IsAssignableFrom<IGenericResult<IEvaluationImplementationConfiguration>>(_stored);
        Assert.True(stored.IsFailure);
        Assert.Contains(words, stored.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Then("it is refused, and the line {string} is the only line written")]
    public void ItIsRefusedAndTheLineIsWritten(string code)
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult<IEvaluationImplementationConfiguration>>(_stored).IsFailure);
        Assert.Equal(OperationsResultCodes.ByName(code).Code, Assert.Single(_logger.Entries).Event.Name);
    }

    [Then("it is refused with the code {string}, saying {string}")]
    public void ItIsRefusedWithTheCode(string code, string words)
    {
        var stored = Assert.IsAssignableFrom<IGenericResult<IEvaluationImplementationConfiguration>>(_stored);
        Assert.True(stored.IsFailure);
        Assert.Equal(OperationsResultCodes.ByName(code).Code, Assert.Single(_logger.Entries).Event.Name);
        Assert.Contains(words, stored.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }
}
