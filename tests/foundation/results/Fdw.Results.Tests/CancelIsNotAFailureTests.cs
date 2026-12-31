using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6067, the flip (FDW-6051): a cancelled result is not a failure, so <c>IsFailure</c> is false
/// for a cancel. A failed result is built from a failure number (20000 and more): <c>Failure.From</c> and <c>Chain</c> handed a band-1 number answer
/// the named Internal refusal <see cref="FailureGivenNonFailureNumber"/>, never an exception.
/// </summary>
public sealed class CancelIsNotAFailureTests
{
    private static GenericMessage Coded(int number, string text = "the store refused the row") =>
        new(MessageSeverity.Error, text, "TEST-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), "Test", number);

    private static IResultCode Code(int id)
    {
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(false);
        var code = new Mock<IResultCode>();
        code.Setup(c => c.Severity).Returns(severity.Object);
        code.Setup(c => c.Id).Returns(id);
        code.Setup(c => c.Code).Returns("TEST-" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        code.Setup(c => c.Domain).Returns("Test");
        code.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("formatted");
        return code.Object;
    }

    private static Result Cancel() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static void ShouldBeRefused(Result result, int given)
    {
        result.IsSuccess.ShouldBeFalse();
        result.IsCancelled.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(FailureGivenNonFailureNumber.ResultCode);
        FailureCategory.Of(result).ShouldNotBeNull().Name.ShouldBe("Internal");
        result.Messages.ShouldHaveSingleItem().Message.ShouldContain(given.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    #region What a result says it is

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelIsNeitherASuccessNorAFailure()
    {
        var cancel = Cancel();

        cancel.IsSuccess.ShouldBeFalse();
        cancel.IsFailure.ShouldBeFalse();
        cancel.IsCancelled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelPassedUpStaysNotAFailure()
    {
        var cancel = Cancel();

        cancel.PassUp<int>().IsFailure.ShouldBeFalse();
        cancel.Caused(Coded(71045, "the export was stopped")).IsFailure.ShouldBeFalse();
        cancel.Chain(Code(71045)).IsFailure.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureIsAFailureAndASuccessIsNot()
    {
        Result failure = Failure.From(Coded(21000));
        var success = Result.Succeeded();

        failure.IsFailure.ShouldBeTrue();
        success.IsFailure.ShouldBeFalse();
    }

    #endregion

    #region Failure.From and Chain take a failure number

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfACodeBelow20000IsRefused()
    {
        ShouldBeRefused(Failure.From(Code(19999)), 19999);
        ShouldBeRefused(Failure.From(Code(19999), NullLogger.Instance), 19999);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfTheCancelledCodeIsRefused()
    {
        ShouldBeRefused(Failure.From(ResultsResultCodes.ByName("Cancelled")), CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfTheFirstFailureNumberIsAFailureWithThatCode()
    {
        Result result = Failure.From(Code(20000));

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldNotBeNull().Id.ShouldBe(20000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfAMessageBelow20000IsRefused()
    {
        ShouldBeRefused(Failure.From(Coded(11036, "starting")), 11036);
        ShouldBeRefused(Failure.From(Coded(10010, "stopped")), 10010);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfAMessageWithNoNumberIsAFailure()
    {
        Result result = Failure.From(new GenericMessage("script refused"));

        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfSeveralMessagesWithNoFailureNumberIsRefused()
    {
        ShouldBeRefused(Failure.From([Coded(11036, "starting"), Coded(19999, "still progress")]), 11036);
        ShouldBeRefused(Failure.From([Coded(11036, "starting"), new GenericMessage("script refused")]), 11036);
        ShouldBeRefused(Failure.From([Coded(10001, "done")]), 10001);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureOfSeveralMessagesWithAFailureNumberIsAFailure()
    {
        Result result = Failure.From([Coded(11036, "starting"), Coded(21023, "no input rows")]);

        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(21023);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ChainOfACodeBelow20000IsRefusedEvenOverACancel()
    {
        ShouldBeRefused(Failure.From(Coded(70000)).Chain(Code(19999)), 19999);
        ShouldBeRefused(Failure.From(Coded(70000)).Chain(Code(19999), NullLogger.Instance), 19999);
        ShouldBeRefused(Cancel().Chain(Code(19999)), 19999);
        ShouldBeRefused(Cancel().Chain(Code(19999), NullLogger.Instance), 19999);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheRefusalIsAnInternalFailureOfItsOwnNumber()
    {
        FailureGivenNonFailureNumber.ResultCode.ShouldBe(91009);
        FailureGivenNonFailureNumber.Code.ShouldBe("RESULTS-91009");
    }

    #endregion
}
