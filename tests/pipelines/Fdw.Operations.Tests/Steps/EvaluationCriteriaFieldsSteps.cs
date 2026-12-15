using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Policies;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of EvaluationCriteriaFields.feature (FDW-9589): the fields a rule's criteria reads, and the policy types its rules fire.</summary>
[Binding]
internal sealed class EvaluationCriteriaFieldsSteps
{
    [Then("the fields read by {string} or by {string} and {string} together are {string}")]
    public static void TheFieldsRead(string first, string second, string third, string expected)
    {
        static FilterCondition AtLeast(string field, object value) =>
            new() { PropertyName = field, Operator = FilterOperators.ByName("GreaterThanOrEqual"), Value = value };

        var criteria = new FilterGroup
        {
            Operator = LogicalOperator.Or,
            Nodes = [AtLeast(first, 3), new FilterGroup { Operator = LogicalOperator.And, Nodes = [AtLeast(second, 1L), AtLeast(third, 1)] }],
        };

        Assert.Equal(expected.Split(',', StringSplitOptions.TrimEntries), EvaluationCriteria.FieldsNamed(criteria));
    }

    [Then("the policy types are {string}")]
    public static void ThePolicyTypesAre(string types) =>
        Assert.Equal(types.Split(',', StringSplitOptions.TrimEntries), PolicyTypes.All().Values.Select(type => type.Name).Order(StringComparer.Ordinal));
}
