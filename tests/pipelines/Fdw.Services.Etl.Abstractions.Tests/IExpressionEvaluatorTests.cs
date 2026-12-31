using Fdw.Results;
using Fdw.Messages;
using Fdw.Services.Etl.Abstractions;

namespace Fdw.Services.Etl.Abstractions.Tests;

/// <summary>
/// Tests for IExpressionEvaluator interface contract.
/// </summary>
public class IExpressionEvaluatorTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluateCanBeCalledWithValidExpression()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();
        var variables = new Dictionary<string, object?> { ["x"] = 5 };

        // Act
        var result = evaluator.Evaluate<int>("x * 2", variables);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(10);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluateReturnsTypedResult()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();
        var variables = new Dictionary<string, object?> { ["name"] = "Test" };

        // Act
        var result = evaluator.Evaluate<string>("name + ' Result'", variables);

        // Assert
        result.ShouldHaveSucceeded().ShouldBe("Test Result");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluateHandlesEmptyVariables()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();
        var variables = new Dictionary<string, object?>();

        // Act
        var result = evaluator.Evaluate<int>("42", variables);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(42);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluatePredicateCanBeCalledWithBooleanExpression()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();
        var variables = new Dictionary<string, object?> { ["age"] = 25 };

        // Act
        var result = evaluator.EvaluatePredicate("age > 18", variables);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluatePredicateReturnsFalseForFalseCondition()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();
        var variables = new Dictionary<string, object?> { ["age"] = 15 };

        // Act
        var result = evaluator.EvaluatePredicate("age > 18", variables);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ValidateExpressionCanBeCalledWithValidExpression()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();

        // Act
        var result = evaluator.ValidateExpression("x + y");

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ValidateExpressionReturnsFailureForInvalidExpression()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();

        // Act
        var result = evaluator.ValidateExpression("invalid expression !!!");

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void ValidateExpressionHandlesEmptyString()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator();

        // Act
        var result = evaluator.ValidateExpression(string.Empty);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluateReturnsFailureWhenExpressionIsInvalid()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator(shouldFail: true);
        var variables = new Dictionary<string, object?>();

        // Act
        var result = evaluator.Evaluate<int>("invalid", variables);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void EvaluatePredicateReturnsFailureWhenExpressionIsInvalid()
    {
        // Arrange
        var evaluator = new TestExpressionEvaluator(shouldFail: true);
        var variables = new Dictionary<string, object?>();

        // Act
        var result = evaluator.EvaluatePredicate("invalid", variables);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    /// <summary>
    /// Test implementation of IExpressionEvaluator.
    /// </summary>
    [ExcludeFromCodeCoverage]
    private sealed class TestExpressionEvaluator : IExpressionEvaluator
    {
        private readonly bool _shouldFail;

        public TestExpressionEvaluator(bool shouldFail = false)
        {
            _shouldFail = shouldFail;
        }

#pragma warning disable CA1859 // explicit interface implementation parameter, cannot narrow
        public Result<T> Evaluate<T>(string expression, IReadOnlyDictionary<string, object?> variables)
#pragma warning restore CA1859
        {
            if (_shouldFail)
            {
                return Failure.From(new GenericMessage("Evaluation failed"));
            }

            // Simulate simple evaluation
            if (expression == "x * 2" && variables.TryGetValue("x", out var x))
            {
                return Result<T>.Succeeded((T)(object)((int)x! * 2));
            }
            if (expression == "name + ' Result'" && variables.TryGetValue("name", out var name))
            {
                return Result<T>.Succeeded((T)(object)$"{name} Result");
            }
            if (expression == "42")
            {
                return Result<T>.Succeeded((T)(object)42);
            }

            return Result<T>.NoValue();
        }

        public Result<bool> EvaluatePredicate(string expression, IReadOnlyDictionary<string, object?> variables)
        {
            if (_shouldFail)
            {
                return Failure.From(new GenericMessage("Evaluation failed"));
            }

            if (expression == "age > 18" && variables.TryGetValue("age", out var age))
            {
                return Result<bool>.Succeeded((int)age! > 18);
            }

            return Result<bool>.Succeeded(true);
        }

        public Result ValidateExpression(string expression)
        {
            if (string.IsNullOrEmpty(expression))
            {
                return Failure.From(new GenericMessage("Expression is empty"));
            }

            if (expression.Contains("invalid", System.StringComparison.Ordinal))
            {
                return Failure.From(new GenericMessage("Invalid expression syntax"));
            }

            return Result.Succeeded();
        }
    }
}
