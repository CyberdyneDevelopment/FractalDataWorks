using Fdw.Operations.Configuration;
using Fdw.Operations.Validators;
using FluentValidation.Results;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of EvaluationValidators.feature (FDW-4046, FDW-9493, FDW-9589): the real validators of a rule, its filter groups and its conditions.</summary>
[Binding]
internal sealed class EvaluationValidatorSteps
{
    private EvaluationRuleConfiguration? _rule;
    private EvaluationFilterGroupConfiguration? _group;
    private EvaluationFilterConditionConfiguration? _condition;
    private ValidationResult? _result;

    private static EvaluationFilterConditionConfiguration Condition() =>
        new() { Id = Guid.NewGuid(), Ordinal = 1, FieldName = "consecutiveFailures", Operator = "GreaterThanOrEqual", Value = "3", DataType = "Int64" };

    private static EvaluationFilterGroupConfiguration Group() => new() { Id = Guid.NewGuid(), Ordinal = 1, Operator = "All", Conditions = [Condition()] };

    private static EvaluationRuleConfiguration Rule() => new() { Id = Guid.NewGuid(), Ordinal = 1, PolicyId = Guid.NewGuid(), FilterGroups = [Group()] };

    private ValidationResult Result() => Assert.IsType<ValidationResult>(_result);

    [Given("a rule that refers to a policy")]
    public void ARuleThatRefersToAPolicy() => _rule = Rule();

    [Given("a rule that refers to no policy")]
    public void ARuleThatRefersToNoPolicy()
    {
        var rule = Rule();
        rule.PolicyId = Guid.Empty;
        _rule = rule;
    }

    [Given("a filter group whose operator is {string} and whose parent is none")]
    public void AGroupWithNoParent(string op)
    {
        var group = Group();
        group.Operator = op;
        _group = group;
    }

    [Given("a filter group whose operator is {string} and whose parent is the empty Id")]
    public void AGroupWithTheEmptyParent(string op)
    {
        AGroupWithNoParent(op);
        Assert.IsType<EvaluationFilterGroupConfiguration>(_group).ParentGroupId = Guid.Empty;
    }

    [Given("a condition on {string} compared by {string} with the value {string} of the data type {string}")]
    public void ACondition(string field, string op, string value, string dataType) => _condition = ConditionOf(field, op, value, dataType);

    [Given("a condition on {string} compared by {string} with the value none of the data type {string}")]
    public void AConditionWithNoValue(string field, string op, string dataType) => _condition = ConditionOf(field, op, null, dataType);

    private static EvaluationFilterConditionConfiguration ConditionOf(string field, string op, string? value, string dataType)
    {
        var condition = Condition();
        condition.FieldName = field;
        condition.Operator = op;
        condition.Value = value;
        condition.DataType = dataType;
        return condition;
    }

    [When("the rule is validated")]
    public void TheRuleIsValidated() => _result = new EvaluationRuleConfigurationValidator().Validate(Assert.IsType<EvaluationRuleConfiguration>(_rule));

    [When("the filter group is validated")]
    public void TheGroupIsValidated() => _result = new EvaluationFilterGroupConfigurationValidator().Validate(Assert.IsType<EvaluationFilterGroupConfiguration>(_group));

    [When("the condition is validated")]
    public void TheConditionIsValidated() =>
        _result = new EvaluationFilterConditionConfigurationValidator().Validate(Assert.IsType<EvaluationFilterConditionConfiguration>(_condition));

    [Then("it passes")]
    public void ItPasses() => Assert.True(Result().IsValid, string.Join("; ", Result().Errors.Select(error => error.ErrorMessage)));

    [Then("it is refused for {string}")]
    public void ItIsRefusedFor(string property) =>
        Assert.Contains(Result().Errors, error => string.Equals(error.PropertyName, property, StringComparison.Ordinal));
}
