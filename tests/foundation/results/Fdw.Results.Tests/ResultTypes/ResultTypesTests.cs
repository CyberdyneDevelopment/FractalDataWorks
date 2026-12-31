using System;
using System.Linq;
using System.Reflection;
using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-5475: <c>ResultTypes.ByCode</c> gives the option for a code, then the option for the code's band, then the collection's own
/// NotFound, whose Process returns a failure; a band option passes a failure up with its messages, cause and details.
/// </summary>
public sealed class ResultTypesTests
{
    private static readonly int[] FailureBands = [2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    private static GenericMessage Coded(int number, string text = "failed") => new(MessageSeverity.Error, text, "TEST-" + number, "Test", number);

    private static Result<string> Handle(Result received, ResultContext? context = null) =>
        ResultTypes.ByCode(received.FailureResultCode()).Process<string>(received, context ?? new ResultContext());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACodeWithItsOwnOptionGivesThatOptionBeforeItsBand()
    {
        ResultTypes.ByCode(ProbeResultType.ProbeCode).ShouldBeOfType<ProbeResultType>();
        ResultTypes.ByCode(ProbeResultType.ProbeCode - 1).ShouldBeOfType<InternalResultType>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACodeWithNoOptionOfItsOwnGivesTheOptionOfItsBand()
    {
        foreach (var band in FailureBands)
        {
            var option = ResultTypes.ByCode((band * 10000) + 123);

            option.Id.ShouldBe(band);
            option.ShouldBeAssignableTo<BandResultTypeBase>();
        }
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(9999)]
    [InlineData(10001)]
    [InlineData(160001)]
    public void ANumberThatReachesNoOptionGivesNotFound(int? code)
    {
        ResultTypes.ByCode(code).ShouldBeSameAs(ResultTypes.NotFound);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EveryOptionStatesItsIdInItsAttributeAndAllIdsAreCodesOrBands()
    {
        foreach (var option in ResultTypes.All())
        {
            var type = option.GetType();
            var code = type.GetCustomAttribute<ResultCodeOptionAttribute>();
            var band = type.GetCustomAttribute<ResultBandOptionAttribute>();

            (code is null).ShouldNotBe(band is null, type.Name + " states its code or its band, one of them");
            if (code is not null)
            {
                option.Id.ShouldBe(code.Code);
                option.Id.ShouldBeGreaterThanOrEqualTo(10000);
            }
            else
            {
                option.Id.ShouldBe(band!.Band);
                option.Id.ShouldBeInRange(1, 15);
            }
        }

        FailureBands.ShouldBeSubsetOf(ResultTypes.All().Select(option => option.Id));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheOptionOfACodeProcessesIt()
    {
        var result = Handle(Failure.From(Coded(ProbeResultType.ProbeCode)));

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe(ProbeResultType.MarkerCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ABandOptionKeepsTheMessagesTheCauseAndTheDetailsOfTheFailure()
    {
        var first = Coded(30001, "row missing");
        var inner = Failure.From(Coded(70000, "store down"));
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(false);
        var code = new Mock<IResultCode>();
        code.Setup(c => c.Severity).Returns(severity.Object);
        code.Setup(c => c.Id).Returns(30003);
        code.Setup(c => c.Code).Returns("TEST-30003");
        code.Setup(c => c.Domain).Returns("Test");
        code.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("formatted");
        var received = ((Result)inner).Chain(code.Object).WithDetails(ResultDetails.Create("connectionId", "abc"));

        var passedUp = ResultTypes.Missing.Process<int>(received.Caused(first), new ResultContext());

        passedUp.IsFailure.ShouldBeTrue();
        passedUp.Messages.ShouldContain(first);
        passedUp.Code.ShouldBeSameAs(received.Code);
        passedUp.RootCause.GetValueOrDefault().Value.ShouldBeSameAs(inner);
        passedUp.Details.ShouldNotBeNull().Data["connectionId"].ShouldBe("abc");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ABandOptionAddsTheCallersMessageLastAndTheCallersDetails()
    {
        var received = Failure.From(Coded(30001, "row missing")).WithDetails(ResultDetails.Create("a", 1));
        var context = new ResultContext(Coded(40000, "the reading could not be loaded"), ResultDetails.Create("b", 2));

        var passedUp = Handle(received, context);

        passedUp.Messages.Select(message => message.Message).ShouldBe(["row missing", "the reading could not be loaded"]);
        passedUp.FailureResultCode().ShouldBe(30001);
        var data = passedUp.Details.ShouldNotBeNull().Data;
        data["a"].ShouldBe(1);
        data["b"].ShouldBe(2);
        received.Messages.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ABandOptionGivenASuccessFailsWithTheConversionsOwnMessage()
    {
        var result = ResultTypes.Validation.Process<string>(Result.Succeeded(), new ResultContext());

        // Why SuccessPassedUp (FDW-8212): the option passes the result up, and PassUp refuses a success with its own failure.
        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(SuccessPassedUp.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void NotFoundGivenACodeNothingHandlesFailsWithAMessageThatNamesTheCode()
    {
        var result = Handle(Failure.From(Coded(160001)));

        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(NoResultTypeForCode.ResultCode);
        result.Messages.ShouldHaveSingleItem().Message.ShouldContain("160001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void NotFoundGivenAFailureThatDeclaresNoCodeFailsWithAMessageThatSaysSo()
    {
        var received = Failure.From(new GenericMessage(MessageSeverity.Error, "store failed", "TEST-71000", "Test"));

        var result = Handle(received);

        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(NoResultCodeDeclared.ResultCode);
        result.Messages.ShouldHaveSingleItem().Message.ShouldContain("store failed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCollectionsOwnMessagesSitInThePackagesRangeAndTheirCodeTextCarriesTheNumber()
    {
        NoResultCodeDeclared.ResultCode.ShouldBe(91003);
        NoResultCodeDeclared.Code.ShouldBe("RESULTS-91003");
        NoResultTypeForCode.ResultCode.ShouldBe(91004);
        NoResultTypeForCode.Code.ShouldBe("RESULTS-91004");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void NotFoundHoldsTheIdZeroAndNeverReturnsNull()
    {
        ResultTypes.NotFound.Id.ShouldBe(0);
        ResultTypes.NotFound.Process<string>(Result.Succeeded(), new ResultContext()).IsFailure.ShouldBeTrue();
    }
}
