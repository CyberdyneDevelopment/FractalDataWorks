using System.Linq;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Fdw.Results.Tests.Steps;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6060: a cancel is neither a success nor a failure (FDW-6051). It holds no value, and it keeps its code, details and messages through
/// every way it is passed up. The codes a factory refuses are in ResultUnions.feature.
/// </summary>
public sealed class ResultCancelledTests
{
    private static readonly IResultCode Code = ResultsResultCodes.ByName("Cancelled");

    private static void ShouldBeCancelled(Result result)
    {
        result.IsCancelled.ShouldBeTrue();
        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeFalse();
        result.Code.ShouldBeSameAs(Code);
        result.FailureResultCode().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelMadeFromTheCodeHoldsItsTextAndItsDetails()
    {
        var details = ResultDetails.Create("operation", "export");

        var result = Cancelled.From(Code, details).ToResult();

        ShouldBeCancelled(result);
        result.Details.ShouldBeSameAs(details);
        var message = result.Messages.ShouldHaveSingleItem();
        message.Code.ShouldBe("RESULTS-10010");
        message.Message.ShouldBe(Code.MessageTemplate);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelMadeFromAMessageHoldsTheCancelledCodeAndTheMessageAsItIs()
    {
        var message = UnionParts.Message(10992, "the export was stopped by its caller");

        var result = ((Unsuccessful)Cancelled.From(message)).ToResult();

        ShouldBeCancelled(result);
        result.Messages.ShouldHaveSingleItem().ShouldBeSameAs(message);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelMadeFromAMessageWithNoTextHoldsNoMessageAndNotTheUnstatedFailure()
    {
        var result = ((Unsuccessful)Cancelled.From(new GenericMessage(string.Empty))).ToResult();

        ShouldBeCancelled(result);
        result.Messages.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelOfAResultWithAValueHoldsNone()
    {
        var result = Cancelled.From(Code).ToResult<int>();

        result.IsCancelled.ShouldBeTrue();
        result.HasSucceeded(out var value).ShouldBeFalse();
        value.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelPassedUpKeepsItsCodeMessagesAndDetails()
    {
        var details = ResultDetails.Create("operation", "export");
        var source = Cancelled.From(Code, details).ToResult();

        var passedUp = source.PassUp<string>();

        ShouldBeCancelled(passedUp.WithoutValue());
        passedUp.Details.ShouldBeSameAs(details);
        passedUp.Messages.ShouldBe(source.Messages);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCallersMessageIsAddedLastAndTheCancelStaysOne()
    {
        var caused = Cancelled.From(Code).ToResult().Caused(UnionParts.Message(71045, "the export was stopped"));

        ShouldBeCancelled(caused);
        caused.Messages.Select(message => message.Message).ShouldBe([Code.MessageTemplate, "the export was stopped"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelChainedUnderACodeStaysOneWithTheCodesTextLastAndBothDetails()
    {
        var chained = Cancelled.From(Code, ResultDetails.Create("a", 1)).ToResult()
            .Chain(UnionParts.Code(71000, "TEST-71000"), ResultDetails.Create("b", 2));

        ShouldBeCancelled(chained);
        chained.Messages.Select(message => message.Code).ShouldBe(["RESULTS-10010", "TEST-71000"]);
        chained.Messages[1].Message.ShouldBe("The text of TEST-71000");
        chained.Details.ShouldNotBeNull().Data["a"].ShouldBe(1);
        chained.Details.ShouldNotBeNull().Data["b"].ShouldBe(2);
    }
}
