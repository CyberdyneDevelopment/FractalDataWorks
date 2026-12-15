using Fdw.Data.Abstractions;
using Fdw.Operations.Evaluations;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// FDW-4402: a stored filter group names its operator by the word All or Any, as it always did; the words are looked up through
/// the collection's ByWord, and a word that is neither is not found.
/// </summary>
public class EvaluationGroupOperatorsTests
{
    [Fact]
    public void AllMeansAndAndAnyMeansOr()
    {
        EvaluationGroupOperators.ByWord("All").Logical.ShouldBe(LogicalOperator.And);
        EvaluationGroupOperators.ByWord("Any").Logical.ShouldBe(LogicalOperator.Or);
    }

    [Theory]
    [InlineData("all")]
    [InlineData("And")]
    [InlineData("Or")]
    [InlineData("")]
    public void AnyOtherWordIsNotFound(string word)
    {
        ReferenceEquals(EvaluationGroupOperators.ByWord(word), EvaluationGroupOperators.NotFound).ShouldBeTrue();
    }
}
