using Fdw.Operations.Configuration;
using Fdw.Operations.Validators;

namespace Fdw.Operations.Tests.Validators;

/// <summary>Tests for the validators of the evaluation configurations (FDW-4046): a required field left out is refused, and a name the collections do not hold is refused.</summary>
public sealed class EvaluationConfigurationValidatorsTests
{
    private static EvaluationFilterConditionConfiguration Condition() =>
        new() { Id = Guid.NewGuid(), Ordinal = 1, FieldName = "consecutiveFailures", Operator = "GreaterThanOrEqual", Value = "3", DataType = "Int64" };

    private static EvaluationFilterGroupConfiguration Group() =>
        new() { Id = Guid.NewGuid(), Ordinal = 1, Operator = "All", Conditions = [Condition()] };

    private static EvaluationRuleConfiguration Rule() =>
        new() { Id = Guid.NewGuid(), Ordinal = 1, Escalation = "Alert", EscalationPolicy = "Standard", FilterGroups = [Group()] };

    private static EvaluationImplementationConfiguration Evaluation() =>
        new() { Id = Guid.NewGuid(), Name = "FailureRun", Implementation = "PipelineFailures", SubjectKind = "Pipeline", Rules = [Rule()] };

    private static EvaluationParameterConfiguration Parameter() =>
        new() { Id = Guid.NewGuid(), Name = "FieldName", Value = "Age", DataType = "String", Ordinal = 1 };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ACompleteEvaluationWithItsRulesAndParametersPasses()
    {
        var evaluation = Evaluation();
        evaluation.Parameters = [Parameter()];

        new EvaluationImplementationConfigurationValidator().Validate(evaluation).IsValid.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    [InlineData("", "PipelineFailures", "Pipeline", "Name")]
    [InlineData("FailureRun", "", "Pipeline", "Implementation")]
    [InlineData("FailureRun", "PipelineFailures", "", "SubjectKind")]
    [InlineData("FailureRun", "PipelineFailures", "Galaxy", "SubjectKind")]
    public void AnEvaluationWithoutANameATypeOrAKnownSubjectKindIsRefused(string name, string implementation, string kind, string property)
    {
        var evaluation = Evaluation();
        evaluation.Name = name;
        evaluation.Implementation = implementation;
        evaluation.SubjectKind = kind;

        var result = new EvaluationImplementationConfigurationValidator().Validate(evaluation);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(error => error.PropertyName == property);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RulesAndParametersThatRepeatAnOrdinalAreRefused()
    {
        var evaluation = Evaluation();
        evaluation.Rules = [Rule(), Rule()];
        evaluation.Parameters = [Parameter(), Parameter()];

        var result = new EvaluationImplementationConfigurationValidator().Validate(evaluation);

        result.Errors.ShouldContain(error => error.PropertyName == "Rules");
        result.Errors.ShouldContain(error => error.PropertyName == "Parameters");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ARuleBelowAEvaluationIsCheckedWhenTheEvaluationIsWritten()
    {
        var evaluation = Evaluation();
        evaluation.Rules[0].Escalation = "Nothing";

        new EvaluationImplementationConfigurationValidator().Validate(evaluation).Errors.ShouldContain(error => error.PropertyName == "Rules[0].Escalation");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ARuleNeedsAnEscalationThatExistsAndWhatItNeeds()
    {
        var validator = new EvaluationRuleConfigurationValidator();
        var noEscalation = Rule();
        noEscalation.Escalation = string.Empty;
        var unknown = Rule();
        unknown.Escalation = "Nothing";
        var alertWithoutPolicy = Rule();
        alertWithoutPolicy.EscalationPolicy = null;
        var notifyWithoutRules = Rule();
        notifyWithoutRules.Escalation = "Notify";

        validator.Validate(Rule()).IsValid.ShouldBeTrue();
        validator.Validate(noEscalation).Errors.ShouldContain(error => error.PropertyName == "Escalation");
        validator.Validate(unknown).Errors.ShouldContain(error => error.PropertyName == "Escalation");
        validator.Validate(alertWithoutPolicy).Errors.ShouldContain(error => error.PropertyName == "EscalationPolicy");
        validator.Validate(notifyWithoutRules).Errors.ShouldContain(error => error.PropertyName == "Notifications");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void AFilterGroupNeedsAllOrAnyAndARealParent()
    {
        var validator = new EvaluationFilterGroupConfigurationValidator();
        var noOperator = Group();
        noOperator.Operator = string.Empty;
        var other = Group();
        other.Operator = "Some";
        var emptyParent = Group();
        emptyParent.ParentGroupId = Guid.Empty;

        validator.Validate(Group()).IsValid.ShouldBeTrue();
        validator.Validate(noOperator).Errors.ShouldContain(error => error.PropertyName == "Operator");
        validator.Validate(other).Errors.ShouldContain(error => error.PropertyName == "Operator");
        validator.Validate(emptyParent).Errors.ShouldContain(error => error.PropertyName == "ParentGroupId");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    [InlineData("", "GreaterThan", "3", "Int64", "FieldName")]
    [InlineData("rejected", "", "3", "Int64", "Operator")]
    [InlineData("rejected", "Nearly", "3", "Int64", "Operator")]
    [InlineData("rejected", "In", "3", "Int64", "Operator")]
    [InlineData("rejected", "GreaterThan", "3", "", "DataType")]
    [InlineData("rejected", "GreaterThan", "3", "Decimal", "DataType")]
    [InlineData("rejected", "GreaterThan", null, "Int64", "Value")]
    [InlineData("rejected", "GreaterThan", "many", "Int64", "Value")]
    public void AConditionWithoutAFieldAKnownOperatorADataTypeAndAReadableValueIsRefused(string field, string op, string? value, string dataType, string property)
    {
        var condition = Condition();
        condition.FieldName = field;
        condition.Operator = op;
        condition.Value = value;
        condition.DataType = dataType;

        new EvaluationFilterConditionConfigurationValidator().Validate(condition).Errors.ShouldContain(error => error.PropertyName == property);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ACompleteConditionPasses()
    {
        new EvaluationFilterConditionConfigurationValidator().Validate(Condition()).IsValid.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ANotificationNeedsTheNameOfTheRuleItSends()
    {
        var validator = new EvaluationRuleNotificationConfigurationValidator();

        validator.Validate(new EvaluationRuleNotificationConfiguration { Id = Guid.NewGuid(), NotificationRuleName = "OnCall", Ordinal = 1 }).IsValid.ShouldBeTrue();
        validator.Validate(new EvaluationRuleNotificationConfiguration { Id = Guid.NewGuid(), NotificationRuleName = string.Empty, Ordinal = 1 }).Errors
            .ShouldContain(error => error.PropertyName == "NotificationRuleName");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    [InlineData("", "Age", "String", "Name")]
    [InlineData("FieldName", "Age", "", "DataType")]
    [InlineData("MinValue", "1", "Money", "DataType")]
    [InlineData("MinValue", null, "Double", "Value")]
    [InlineData("MinValue", "low", "Double", "Value")]
    public void AParameterWithoutANameADataTypeAndAReadableValueIsRefused(string name, string? value, string dataType, string property)
    {
        var parameter = Parameter();
        parameter.Name = name;
        parameter.Value = value;
        parameter.DataType = dataType;

        new EvaluationParameterConfigurationValidator().Validate(parameter).Errors.ShouldContain(error => error.PropertyName == property);
    }
}
