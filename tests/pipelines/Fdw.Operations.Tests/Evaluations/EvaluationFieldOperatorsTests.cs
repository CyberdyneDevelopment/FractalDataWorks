using Fdw.Data;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>Tests for the comparisons an evaluation field accepts (FDW-4001): one rule from the value type, every name a FilterOperators option.</summary>
public sealed class EvaluationFieldOperatorsTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void EveryNameTheRuleCanAnswerIsAFilterOperatorsOption()
    {
        foreach (var name in EvaluationFieldOperators.All)
        {
            ReferenceEquals(FilterOperators.ByName(name), FilterOperators.NotFound).ShouldBeFalse(name);
        }

        new[] { typeof(long), typeof(int), typeof(double), typeof(decimal), typeof(TimeSpan), typeof(DateTimeOffset), typeof(bool), typeof(string), typeof(Guid) }
            .SelectMany(EvaluationFieldOperators.For)
            .Distinct(StringComparer.Ordinal)
            .ShouldAllBe(name => EvaluationFieldOperators.All.Contains(name));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void NumbersTimesAndDurationsAreOrderedBooleansAreNotAndStringsMatchText()
    {
        EvaluationFieldOperators.For(typeof(long)).ShouldBe(["Equal", "NotEqual", "GreaterThan", "GreaterThanOrEqual", "LessThan", "LessThanOrEqual"]);
        EvaluationFieldOperators.For(typeof(TimeSpan)).ShouldBe(EvaluationFieldOperators.For(typeof(long)));
        EvaluationFieldOperators.For(typeof(long?)).ShouldBe(EvaluationFieldOperators.For(typeof(long)));
        EvaluationFieldOperators.For(typeof(bool)).ShouldBe(["Equal", "NotEqual"]);
        EvaluationFieldOperators.For(typeof(string)).ShouldBe(["Equal", "NotEqual", "Contains", "StartsWith", "EndsWith"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AFieldReadsItsOperatorsFromItsValueType()
    {
        new EvaluationField("rowsIn", typeof(long), "rows", "Rows in.").Operators.ShouldContain("GreaterThan");
        new EvaluationField("state", typeof(string), "text", "State.").Operators.ShouldContain("Contains");
        new EvaluationField("ok", typeof(bool), "flag", "Ok.").Operators.ShouldNotContain("GreaterThan");
    }
}
