using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>Tests for the text the record of a failed run keeps (FDW-10783, FDW-11119).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Behavior")]
public sealed class FailureRecordTextTests
{
    private const string Cause = "the store is down";
    private const string Step = "the run is refused";

    [Fact]
    public void AFailureWithOneMessageKeepsItsClientTextAndItsCode() =>
        FailureRecordText.Of(Failure.From(Client("TEST-71000", Cause))).ShouldBe("the store is down (TEST-71000)");

    [Fact]
    public void AStepAndItsCauseAreBothKeptWithTheCodeOfTheCause() =>
        FailureRecordText.Of(Failure.From([Client("TEST-71000", Cause), Client("TEST-71001", Step)])).ShouldBe("the run is refused: the store is down (TEST-71000)");

    [Fact]
    public void AMessageWithNoClientTextGivesTheTextOfItsCategory() =>
        FailureRecordText.Of(Failure.From(new GenericMessage(MessageSeverity.Error, "Server=db-1 refused", "TEST-71000")))
            .ShouldBe($"{ResultCategories.ById(7).ClientMessage} (TEST-71000)");

    [Fact]
    public void AMessageWithNoFailureCodeAndNoClientTextIsNotKept() =>
        FailureRecordText.Of(Failure.From([Client("TEST-71000", Cause), new GenericMessage("Server=db-1 refused")])).ShouldBe("the store is down (TEST-71000)");

    [Fact]
    public void ACancelKeepsItsOwnMessage() =>
        FailureRecordText.Of(Cancelled.From(new GenericMessage("the run was cancelled"))).ShouldBe("the run was cancelled");

    [Fact]
    public void ARunRefusedBeforeItRunsKeepsNoTextOfAnotherComponent()
    {
        var refusal = new PipelineRunRefusal(PipelineRunOutcomes.RunClaimRefused, Failure.From(new GenericMessage(MessageSeverity.Error, "Server=db-1 refused", "TEST-71000")));

        refusal.Message.ShouldEndWith("(TEST-71000)");
        refusal.Message.ShouldNotContain("db-1");
    }

    private static ClientMessage Client(string code, string text) => new(MessageSeverity.Error, "the log's own line", code, null, text);
}
