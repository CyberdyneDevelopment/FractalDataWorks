using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6063: <c>ResultCode()</c> is the key of the dispatch, <c>ResultTypes.ByCode(result.ResultCode()).Process(result)</c>: a failure's
/// failure code, a cancel's own code (10010), nothing for a success. Before it, the documented key <c>FailureResultCode()</c> answered nothing
/// for a cancel, so the dispatch turned it into the failure NoResultCodeDeclared (91003).
/// </summary>
public sealed class ResultCodeReaderTests
{
    private static GenericMessage Coded(int number, string text = "failed") => new(MessageSeverity.Error, text, "TEST-" + number, "Test", number);

    // The outer code a failing caller chains a received result with; it states every answer Chain reads.
    private static IResultCode OuterCode()
    {
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(false);
        var code = new Mock<IResultCode>();
        code.Setup(c => c.Severity).Returns(severity.Object);
        code.Setup(c => c.Id).Returns(40001);
        code.Setup(c => c.Code).Returns("TEST-40001");
        code.Setup(c => c.Domain).Returns("Test");
        code.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("the export failed");
        return code.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureAnswersItsFailureCode()
    {
        Result failed = Failure.From(Coded(30001, "row missing"));

        failed.ResultCode().ShouldBe(30001);
        failed.ResultCode().ShouldBe(failed.FailureResultCode());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelAnswersItsOwnCode()
    {
        Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult().ResultCode().ShouldBe(CancelledResult.ResultCode);
        ((Result)Cancelled.From(Coded(10992, "stopped"))).ResultCode().ShouldBe(CancelledResult.ResultCode);
        Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>().ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelAFailingCallerPassedUpStillAnswersTheCancelsCode()
    {
        var passedUp = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult().Chain(OuterCode());

        passedUp.IsCancelled.ShouldBeTrue();
        passedUp.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureChainedOverAFailureAnswersTheOuterCode()
    {
        ((Result)Failure.From(Coded(30001, "row missing")).Chain(OuterCode())).ResultCode().ShouldBe(40001);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessAnswersNothing()
    {
        Result.Succeeded().ResultCode().ShouldBeNull();
        Result<int>.Succeeded(5).ResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheDispatchPassesACancelUpAsACancelAndAFailureUpThroughItsBand()
    {
        var cancel = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();
        Result failure = Failure.From(Coded(30001, "row missing"));

        var cancelPassedUp = ResultTypes.ByCode(cancel.ResultCode()).Process<string>(cancel, new ResultContext());
        var failurePassedUp = ResultTypes.ByCode(failure.ResultCode()).Process<string>(failure, new ResultContext());

        cancelPassedUp.IsCancelled.ShouldBeTrue();
        cancelPassedUp.FailureResultCode().ShouldBeNull();
        failurePassedUp.IsFailure.ShouldBeTrue();
        failurePassedUp.FailureResultCode().ShouldBe(30001);
    }
}
