using System;
using System.Linq;
using Fdw.Data;
using Fdw.Operations.Abstractions.Evaluations;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of EvaluationValueKinds.feature (FDW-9499): the comparisons each value kind offers, and a field that reads them from its kind.</summary>
[Binding]
internal sealed class EvaluationValueKindSteps
{
    private EvaluationField? _field;

    private EvaluationField Field() => Assert.IsType<EvaluationField>(_field);

    [Then("every comparison of every value kind is a FilterOperators option")]
    public static void EveryComparisonIsAnOperator()
    {
        var kinds = EvaluationValueKinds.All();
        Assert.NotEmpty(kinds);
        Assert.All(kinds.SelectMany(kind => kind.Operators), name => Assert.False(ReferenceEquals(FilterOperators.ByName(name), FilterOperators.NotFound), name));
    }

    [Then("the value kind {string} holds a {string} and offers {string}")]
    public static void TheKindOffers(string kind, string type, string comparisons)
    {
        var option = EvaluationValueKinds.ByName(kind);
        Assert.False(ReferenceEquals(option, EvaluationValueKinds.NotFound), kind);
        Assert.Equal(type, option.ValueType.Name);
        Assert.Equal(comparisons.Split(", "), option.Operators);
    }

    [Given("a field {string} of the value kind {string}")]
    public void AField(string name, string kind) => _field = new EvaluationField(name, EvaluationValueKinds.ByName(kind), string.Empty, name);

    [Then("the field offers {string} and not {string}")]
    public void TheFieldOffers(string offered, string withheld)
    {
        Assert.Contains(offered, Field().Operators);
        Assert.DoesNotContain(withheld, Field().Operators);
    }

    [Then("the field's value type is the kind's")]
    public void TheFieldsValueType() => Assert.Equal(Field().Kind.ValueType, Field().ValueType);
}
