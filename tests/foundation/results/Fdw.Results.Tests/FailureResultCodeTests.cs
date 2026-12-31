using System;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-5474: a message carries a result code, a result gives back the first failure message's number, and the number survives
/// the ways a failure is passed up. A message that declares none reports none; the number is never read from its Code text.
/// </summary>
public sealed class FailureResultCodeTests
{
    private static GenericMessage Coded(int number) => new(MessageSeverity.Error, "message " + number, "TEST-" + number, "Test", number);

    // A message whose Code text ends in a failure number but that declares no result code.
    private static GenericMessage Uncoded(int number) => new(MessageSeverity.Error, "message " + number, "TEST-" + number, "Test");

    private static Result Failed(IGenericMessage message) => Failure.From(message);

    private static Result Failed(params IGenericMessage[] messages) => Failure.From(messages);

    private static Mock<IResultCode> FailingCode(int id)
    {
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(false);
        var resultCode = new Mock<IResultCode>();
        resultCode.Setup(c => c.Id).Returns(id);
        resultCode.Setup(c => c.Severity).Returns(severity.Object);
        resultCode.Setup(c => c.Code).Returns("TEST-" + id);
        resultCode.Setup(c => c.Domain).Returns("Test");
        resultCode.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("formatted");
        return resultCode;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureBuiltFromACodedMessageGivesItsNumberBack()
    {
        Failed(Coded(70012)).FailureResultCode().ShouldBe(70012);
        Failed(Coded(30000)).PassUp<string>().FailureResultCode().ShouldBe(30000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureBuiltFromAMessageThatDeclaresNoNumberGivesNoneEvenWhenItsCodeTextEndsInOne()
    {
        Failed(Uncoded(70012)).FailureResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessGivesNoNumber()
    {
        Result.Succeeded().FailureResultCode().ShouldBeNull();
        Result<int>.Succeeded(1).FailureResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void WhenAResultHoldsSeveralMessagesTheFirstFailureNumberIsGiven()
    {
        var progress = Coded(10001);
        var undeclared = Uncoded(21000);

        Failed(progress, undeclared, Coded(70012), Coded(30000)).FailureResultCode().ShouldBe(70012);
        Failed(Coded(30000), Coded(70012)).FailureResultCode().ShouldBe(30000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ANumberBelow20000IsNotAFailureNumber()
    {
        // Why Caused: Failure.From refuses a failure built from band-1 numbers alone (FDW-6067), so the progress message rides on a failure that states none.
        Failed(new GenericMessage("script refused")).Caused(Coded(10001)).FailureResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheNumberSurvivesBeingPassedUp()
    {
        Failed(Coded(70012)).PassUp<int>().FailureResultCode().ShouldBe(70012);
        Failed(Coded(30000)).PassUp<string>().WithoutValue().FailureResultCode().ShouldBe(30000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheNumberSurvivesCausedAndIsTheCausesWhenTheCallersMessageIsCodedToo()
    {
        var cause = Failed(Coded(70012));

        cause.Caused(Coded(90000)).FailureResultCode().ShouldBe(70012);
        cause.Caused(Uncoded(90000)).FailureResultCode().ShouldBe(70012);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCallersNumberIsGivenWhenTheCauseDeclaresNone()
    {
        Failed(Uncoded(70012)).Caused(Coded(90000)).FailureResultCode().ShouldBe(90000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheNumberSurvivesWithDetails()
    {
        Failed(Coded(70012)).WithDetails(ResultDetails.Create("connectionId", "abc")).FailureResultCode().ShouldBe(70012);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AChainGivesTheOuterCodesNumberAndRefusesAnOuterCodeWithNoFailureNumber()
    {
        var inner = Failed(Coded(30000));

        inner.Chain(FailingCode(70002).Object).FailureResultCode().ShouldBe(70002);
        // FDW-6067: Chain refuses an outer code below the failure numbers, so it never reaches a reader.
        inner.Chain(FailingCode(0).Object).FailureResultCode().ShouldBe(FailureGivenNonFailureNumber.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureBuiltFromANamedCodeCarriesTheCodesIdOnItsMessage()
    {
        Result failure = Failure.From(FailingCode(71001).Object);

        failure.Messages.ShouldHaveSingleItem().ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(71001);
        failure.FailureResultCode().ShouldBe(71001);
        failure.Code.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ANamedCodeWithAnInnerResultCarriesTheCodesIdOnItsMessage()
    {
        var chained = Failed(Uncoded(31000)).Chain(FailingCode(71002).Object);

        chained.Messages[0].ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(71002);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheUnstatedFailureAndTheMissingValueCarryTheirNumbers()
    {
        var message = MissingValue.Message("Widget").ShouldBeAssignableTo<IResultCodedMessage>();

        message.ResultCode.ShouldBe(MissingValue.ResultCode);
        MissingValue.ResultCode.ShouldBe(90002);
        message.Code.ShouldBe(MissingValue.Code);
        UnstatedFailure.ResultCode.ShouldBe(90001);
        UnstatedFailure.Message().Code.ShouldBe(UnstatedFailure.Code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EveryMessageOfAFlattenedExceptionCarriesTheExceptionNumberAndKeepsItsTypeNameAsItsCode()
    {
        var messages = ExceptionResultExtensions.FlattenException(new InvalidOperationException("outer", new ArgumentException("inner")));

        messages.Count.ShouldBe(2);
        messages.Select(message => message.ShouldBeAssignableTo<IResultCodedMessage>().ResultCode).ShouldAllBe(number => number == ExceptionResultExtensions.FlattenedResultCode);
        ExceptionResultExtensions.FlattenedResultCode.ShouldBe(90000);
        messages.Select(message => message.Code).ShouldBe(["InvalidOperationException", "ArgumentException"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheReadersOfTheCodeTextAreUnchangedForAMessageThatDeclaresNoNumber()
    {
        var failure = Failed(Uncoded(31000));

        FailureCategory.IsMissing(failure).ShouldBeTrue();
        failure.FirstFailureMessage().ShouldNotBeNull().Number.ShouldBe(31000);
    }
}
