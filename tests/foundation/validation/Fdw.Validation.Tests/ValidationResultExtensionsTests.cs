using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Validation.Tests;

public sealed class ValidationResultExtensionsTests
{
    private static readonly ILogger<ValidationResultExtensionsTests> Logger = NullLogger<ValidationResultExtensionsTests>.Instance;

    private static ValidationResult Refused(params (string Property, string Error)[] errors)
        => new(errors.Select(error => new ValidationFailure(error.Property, error.Error)).ToList());

    // ToResult (non-generic) tests
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ToResultReturnsSuccessWhenValid()
    {
        var result = new ValidationResult().ToResult(Logger);

        result.IsSuccess.ShouldBeTrue();
        result.Messages.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ToResultNamesEveryFailedRuleInOneRefusal()
    {
        var result = Refused(("Name", "Name is required"), ("Email", "Email is invalid")).ToResult(Logger);

        result.IsFailure.ShouldBeTrue();
        var message = result.Messages.Single();
        message.Message.ShouldContain("Name: Name is required");
        message.Message.ShouldContain("Email: Email is invalid");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ToResultCarriesANumberInTheValidationBand()
    {
        var result = Refused(("Name", "is required")).ToResult(Logger);

        var message = result.Messages.Single();
        message.Code.ShouldBe("VALIDATION-20001");
        message.ShouldBeAssignableTo<IClientMessage>().ClientText.ShouldNotBeNull().ShouldContain("Name: is required");
    }

    // ToResult<T> (generic) tests
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ToResultReturnsSuccessWithValue()
    {
        var result = new ValidationResult().ToResult("TestValue", Logger);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe("TestValue");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ToResultReturnsFailureWithoutValue()
    {
        var result = Refused(("Name", "is required")).ToResult("TestValue", Logger);

        result.IsFailure.ShouldBeTrue();
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TypedToResultNamesEveryFailedRuleAndCarriesTheNumber()
    {
        var result = Refused(("Name", "Name is required"), ("Port", "Port must be greater than 0")).ToResult("TestValue", Logger);

        result.IsFailure.ShouldBeTrue();
        var message = result.Messages.Single();
        message.Code.ShouldBe("VALIDATION-20001");
        message.Message.ShouldContain("Name: Name is required");
        message.Message.ShouldContain("Port: Port must be greater than 0");
    }
}
