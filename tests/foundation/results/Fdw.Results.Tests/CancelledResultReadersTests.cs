using System;
using System.Linq;
using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6060: a cancelled result is not a failure, whatever number a message of it carries. A caller may add its own coded message to
/// a cancel it passes up (Caused, Process, WithDetails) and that message keeps its number; the readers of a failure answer none for the
/// cancel and the same message on a failed result still answers its number.
/// </summary>
public sealed class CancelledResultReadersTests
{
    private static GenericMessage Coded(int number, string text = "row missing") => new(MessageSeverity.Error, text, "TEST-" + number, "Test", number);

    private static Result CancelledWithAFailureNumberedMessage() =>
        Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult().Caused(Coded(30001));

    private static Result FailedWithTheSameMessage() => Failure.From(Coded(30001));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureResultCodeAnswersNoneForACancelAndTheNumberForAFailure()
    {
        CancelledWithAFailureNumberedMessage().FailureResultCode().ShouldBeNull();
        FailedWithTheSameMessage().FailureResultCode().ShouldBe(30001);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FirstFailureMessageAnswersNoneForACancelAndTheMessageForAFailure()
    {
        CancelledWithAFailureNumberedMessage().FirstFailureMessage().ShouldBeNull();
        FailedWithTheSameMessage().FirstFailureMessage().ShouldNotBeNull().Number.ShouldBe(30001);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureMessagesAnswerNoneForACancelAndEveryNumberedMessageForAFailure()
    {
        CancelledWithAFailureNumberedMessage().FailureMessages().ShouldBeEmpty();
        FailedWithTheSameMessage().FailureMessages().Select(failure => failure.Number).ShouldBe([30001]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureCategoryAnswersNoneForACancelAndTheCategoryForAFailure()
    {
        var cancelled = CancelledWithAFailureNumberedMessage();
        var failed = FailedWithTheSameMessage();

        FailureCategory.Of(cancelled).ShouldBeNull();
        FailureCategory.IsMissing(cancelled).ShouldBeFalse();
        FailureCategory.Of(failed).ShouldNotBeNull().Name.ShouldBe("Missing");
        FailureCategory.IsMissing(failed).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureReasonAndNoValueReasonStillAnswerTheLastMessageOfACancel()
    {
        var cancelled = CancelledWithAFailureNumberedMessage();
        var typed = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>();

        cancelled.FailureReason().Message.ShouldBe("row missing");
        typed.NoValueReason().Message.ShouldBe(ResultsResultCodes.ByName("Cancelled").MessageTemplate);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelsOwnCodeIsStillReadByCancelledResultCode()
    {
        CancelledWithAFailureNumberedMessage().CancelledResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessThatHoldsAFailureNumberedMessageAnswersNoneToo()
    {
        var partial = Result.Succeeded(ResultStatuses.ByName("PartialSuccess"), Coded(30001));

        partial.FailureResultCode().ShouldBeNull();
        partial.FirstFailureMessage().ShouldBeNull();
        partial.FailureMessages().ShouldBeEmpty();
        FailureCategory.Of(partial).ShouldBeNull();
    }
}
