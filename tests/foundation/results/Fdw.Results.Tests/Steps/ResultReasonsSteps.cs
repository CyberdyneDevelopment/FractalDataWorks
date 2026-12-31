using Fdw.Messages;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ResultReasons.feature (FDW-8212).</summary>
[Binding]
internal sealed class ResultReasonsSteps
{
    private readonly IGenericMessage _failureMessage = UnionParts.Message(70001, "The failure's last message");
    private readonly IGenericMessage _cancelMessage = UnionParts.Message(10992, "The cancel's last message");
    private readonly List<(IGenericMessage Expected, IGenericMessage Read)> _reasons = [];
    private readonly List<IGenericMessage> _read = [];
    private readonly List<Action> _reads = [];

    [When("the reasons of a failure and a cancel are read as a result with no value, a result of text and an unsuccessful result")]
    public void ReadUnsuccessfulReasons()
    {
        var failure = Failure.From([UnionParts.Message(70002, "An earlier message"), _failureMessage]);
        var cancel = Cancelled.From(_cancelMessage);

        foreach (var (expected, result, text, unsuccessful) in new[]
                 {
                     (_failureMessage, (Result)failure, (Result<string>)failure, (Unsuccessful)failure),
                     (_cancelMessage, (Result)cancel, (Result<string>)cancel, (Unsuccessful)cancel),
                 })
        {
            _reasons.Add((expected, result.FailureReason()));
            _reasons.Add((expected, text.FailureReason()));
            _reasons.Add((expected, text.NoValueReason()));
            _reasons.Add((expected, unsuccessful.FailureReason()));
        }
    }

    [Then("every reason of the failure is its last message, and every reason of the cancel is its last message")]
    public void EachReasonIsTheLastMessage()
    {
        _reasons.Count.ShouldBe(8);
        foreach (var (expected, read) in _reasons)
            read.ShouldBeSameAs(expected);
    }

    [When("the reason of a cancel built from an empty message is read")]
    public void ReadAnEmptyCancelsReason()
    {
        var cancel = Cancelled.From(GenericMessage.Create(MessageSeverity.Warning, string.Empty, "TEST-10992", "Tests", 10992));
        _read.Add(((Unsuccessful)cancel).FailureReason());
    }

    [Then("the reason is the message numbered {int}")]
    public void TheReasonIsNumbered(int number)
    {
        _read.ShouldHaveSingleItem().ShouldBeAssignableTo<IResultCodedMessage>()!.ResultCode.ShouldBe(number);
    }

    [When("the failure reason and the no-value reason of a None of a result of a number are read")]
    public void ReadANonesReasons()
    {
        var none = Result<int>.NoValue();
        _read.Add(none.FailureReason());
        _read.Add(none.NoValueReason());
    }

    [Then("each reason is the message numbered {int}, which names {word}")]
    public void EachReasonNamesTheValue(int number, string valueType)
    {
        _read.Count.ShouldBe(2);
        foreach (var reason in _read)
        {
            reason.ShouldBeAssignableTo<IResultCodedMessage>()!.ResultCode.ShouldBe(number);
            reason.Message.ShouldContain(valueType);
        }
    }

    [When("the reasons of a success with the value {string} and a success with no value are read")]
    public void ReadSuccessReasons(string value)
    {
        var valued = Result<string>.Succeeded(value);
        var plain = Result.Succeeded();
        _reads.Add(() => valued.FailureReason());
        _reads.Add(() => valued.NoValueReason());
        _reads.Add(() => plain.FailureReason());
    }

    [Then("each read throws, saying a successful result has no failure reason")]
    public void EachReadThrows()
    {
        _reads.Count.ShouldBe(3);
        foreach (var read in _reads)
            Should.Throw<InvalidOperationException>(read).Message.ShouldBe("A successful result has no failure reason.");
    }
}
