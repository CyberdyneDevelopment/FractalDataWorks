using Fdw.Results.Abstractions;
using Fdw.Results.Tests.Steps;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// A result made from a code holds it, writes it to the logger it is given, and gives the codes of its chain from the outermost to the innermost.
/// </summary>
public sealed class ResultFromCodeTests
{
    private readonly ILogger _logger = NullLogger.Instance;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessMadeFromACodeHoldsTheCodeAndItsMessage()
    {
        var code = UnionParts.Code(10001, "TEST-10001", isSuccess: true);

        foreach (var result in new[] { Result.Succeeded(code), Result<int>.Succeeded(42, code).WithoutValue() })
        {
            result.IsSuccess.ShouldBeTrue();
            result.Code.ShouldBeSameAs(code);
            var message = result.Messages.ShouldHaveSingleItem();
            message.Code.ShouldBe("TEST-10001");
            message.Source.ShouldBe("Tests");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureMadeFromACodeHoldsTheCodeAndItsDetails()
    {
        var code = UnionParts.Code(70001, "TEST-70001");
        var details = ResultDetails.Create("StatusCode", 500);

        var failure = Failure.From(code, details);

        failure.Code.ShouldBeSameAs(code);
        failure.Details.ShouldBeSameAs(details);
        failure.CurrentMessage.ShouldBe("The text of TEST-70001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureMadeWithALoggerWritesTheCodeOnceWithItsDetails()
    {
        var code = UnionParts.Code(70001, "TEST-70001");
        var details = ResultDetails.Create("Key", "Value");

        _ = Failure.From(code, _logger);
        _ = Failure.From(code, _logger, details);

        Mock.Get(code).Verify(c => c.Log(_logger, null), Times.Once);
        Mock.Get(code).Verify(c => c.Log(_logger, details), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AChainMadeWithALoggerWritesTheOuterCodeOnceWithItsDetails()
    {
        var code = UnionParts.Code(70002, "TEST-70002");
        var details = ResultDetails.Create("Context", "Save");
        Result inner = Failure.From(UnionParts.Message(70001));

        _ = inner.Chain(code, _logger);
        _ = inner.PassUp<int>().Chain(code, _logger, details);

        Mock.Get(code).Verify(c => c.Log(_logger, null), Times.Once);
        Mock.Get(code).Verify(c => c.Log(_logger, details), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AChainGivesItsCodesFromTheOutermostAndItsInnermostCause()
    {
        var innerCode = UnionParts.Code(70001, "TEST-70001");
        var outerCode = UnionParts.Code(70002, "TEST-70002");
        var inner = Failure.From(innerCode);

        Result chained = inner.Chain(outerCode);

        chained.Code.ShouldBeSameAs(outerCode);
        chained.CodeChain.ShouldBe([outerCode, innerCode]);
        chained.RootCause.ShouldNotBeNull().Messages.ShouldBeSameAs(inner.Messages);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureThatIsNotChainedIsItsOwnRootCauseAndHasNoCodeWhenItsMessageMadeIt()
    {
        var failure = Failure.From(UnionParts.Message(70001));
        Result result = failure;

        result.CodeChain.ShouldBeEmpty();
        result.RootCause.ShouldNotBeNull().Messages.ShouldBeSameAs(failure.Messages);
    }
}
