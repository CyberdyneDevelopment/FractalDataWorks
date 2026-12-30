using System.Linq;
using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6060: <c>ResultTypes.ByCode(10010)</c> is the option that passes a cancelled result up as a cancelled result of the caller's type, and
/// the reader <c>CancelledResultCode()</c> feeds ByCode from the cancelled result's own code (<c>FailureResultCode()</c> answers nothing for a cancel).
/// </summary>
public sealed class CancelledResultTypeTests
{
    private static GenericMessage Coded(int number, string text = "failed") => new(MessageSeverity.Error, text, "TEST-" + number, "Test", number);

    private static Result<string> Handle(Result received, ResultContext? context = null) =>
        ResultTypes.ByCode(received.CancelledResultCode()).Process<string>(received, context ?? new ResultContext());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCodeOfACancelGivesTheCancelledOption()
    {
        var option = ResultTypes.ByCode(CancelledResult.ResultCode);

        option.ShouldBeOfType<CancelledResultType>();
        option.Id.ShouldBe(10010);
        option.ShouldBeSameAs(ResultTypes.Cancelled);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheReaderGivesACancelsOwnCodeAndNothingForAnythingElse()
    {
        var cancelled = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

        cancelled.CancelledResultCode().ShouldBe(10010);
        cancelled.FailureResultCode().ShouldBeNull();
        Result.Succeeded().CancelledResultCode().ShouldBeNull();
        ((Result)Failure.From(Coded(30001))).CancelledResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelBuiltFromAMessageIsReadByTheSameCode()
    {
        Result cancelled = Cancelled.From(new GenericMessage(MessageSeverity.Information, "stopped", "PIPELINES-10992", "Test", 10992));

        cancelled.CancelledResultCode().ShouldBe(10010);
        ResultTypes.ByCode(cancelled.CancelledResultCode()).ShouldBeOfType<CancelledResultType>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ProcessPassesACancelUpAsACancelledResultOfTheCallersType()
    {
        var received = Cancelled.From(ResultsResultCodes.ByName("Cancelled"), ResultDetails.Create("a", 1)).ToResult();

        var passedUp = Handle(received);

        passedUp.IsCancelled.ShouldBeTrue();
        passedUp.IsSuccess.ShouldBeFalse();
        passedUp.Code.ShouldBeSameAs(received.Code);
        passedUp.Messages.ShouldBe(received.Messages);
        passedUp.Details.ShouldNotBeNull().Data["a"].ShouldBe(1);
        passedUp.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ProcessAddsTheCallersMessageLastAndTheCallersDetailsAndStaysCancelled()
    {
        var received = Cancelled.From(ResultsResultCodes.ByName("Cancelled"), ResultDetails.Create("a", 1)).ToResult();
        var context = new ResultContext(Coded(40000, "the reading was stopped"), ResultDetails.Create("b", 2));

        var passedUp = Handle(received, context);

        passedUp.IsCancelled.ShouldBeTrue();
        passedUp.Messages.Last().Message.ShouldBe("the reading was stopped");
        passedUp.FailureResultCode().ShouldBeNull();
        var data = passedUp.Details.ShouldNotBeNull().Data;
        data["a"].ShouldBe(1);
        data["b"].ShouldBe(2);
        received.Messages.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ProcessHandedAFailureAnswersTheNamedFailure()
    {
        var passedUp = ResultTypes.Cancelled.Process<string>(Failure.From(Coded(30001, "row missing")), new ResultContext());

        passedUp.IsCancelled.ShouldBeFalse();
        passedUp.HasSucceeded(out _).ShouldBeFalse();
        passedUp.FailureResultCode().ShouldBe(NotACancelledResult.ResultCode);
        NotACancelledResult.ResultCode.ShouldBe(91008);
        passedUp.Messages.ShouldHaveSingleItem().Code.ShouldBe("RESULTS-91008");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ProcessHandedASuccessAnswersTheNamedFailure()
    {
        var passedUp = ResultTypes.Cancelled.Process<string>(Result.Succeeded(), new ResultContext());

        passedUp.HasSucceeded(out _).ShouldBeFalse();
        passedUp.FailureResultCode().ShouldBe(NotACancelledResult.ResultCode);
    }
}
