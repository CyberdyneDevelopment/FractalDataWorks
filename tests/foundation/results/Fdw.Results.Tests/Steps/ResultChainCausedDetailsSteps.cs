using Fdw.Messages;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ResultChainCausedDetails.feature (FDW-8212).</summary>
[Binding]
internal sealed class ResultChainCausedDetailsSteps
{
    private readonly List<(object Original, object Read, IReadOnlyList<IGenericMessage> Messages)> _caused = [];
    private readonly List<Action> _throws = [];
    private readonly Dictionary<string, Result<int>> _chained = new(StringComparer.Ordinal);
    private readonly List<(Type Expected, object Read, IReadOnlyDictionary<string, object?> Data, string? Held, string? ExpectedHeld)> _detailed = [];
    private readonly List<Result<int>> _causedNone = [];

    [When("a failure and a cancel are each caused with the message {int}, as a result with no value and as a result of text")]
    public void CauseFailureAndCancel(int number)
    {
        var context = UnionParts.Message(number, "Where it surfaced");
        var failure = Failure.From(UnionParts.Message(70001));
        var cancel = Cancelled.From();
        Caused(failure, ((Result)failure).Caused(context));
        Caused(failure, ((Result<string>)failure).Caused(context));
        Caused(cancel, ((Result)cancel).Caused(context));
        Caused(cancel, ((Result<string>)cancel).Caused(context));
    }

    [Then("each is the same kind of result with the message {int} last")]
    public void EachCausedKeepsItsKind(int number)
    {
        _caused.Count.ShouldBe(4);
        foreach (var (original, read, messages) in _caused)
        {
            read.GetType().ShouldBe(original.GetType());
            messages[^1].ShouldBeAssignableTo<IResultCodedMessage>()!.ResultCode.ShouldBe(number);
        }
    }

    [When("a None of a number is caused with the message {int}, and a success with no value and a success with the value {string} are caused")]
    public void CauseNoneAndSuccesses(int number, string value)
    {
        var context = UnionParts.Message(number, "Where it surfaced");
        _causedNone.Add(Result<int>.NoValue().Caused(context));
        var plain = Result.Succeeded();
        var valued = Result<string>.Succeeded(value);
        _throws.Add(() => plain.Caused(context));
        _throws.Add(() => valued.Caused(context));
    }

    [Then("the None gives a failure whose messages are {int} and then {int}")]
    public void TheNoneIsMissingValue(int missing, int context)
    {
        var none = _causedNone.ShouldHaveSingleItem();
        none.IsFailure.ShouldBeTrue();
        none.Messages.Select(message => message.ShouldBeAssignableTo<IResultCodedMessage>()!.ResultCode).ToArray()
            .ShouldBe(new int?[] { missing, context });
    }

    [Then("each success throw says a success has nothing to carry")]
    public void EachSuccessThrows()
    {
        _throws.Count.ShouldBe(2);
        foreach (var cause in _throws)
        {
            var thrown = Should.Throw<ArgumentException>(cause);
            thrown.ParamName.ShouldBe("cause");
            thrown.Message.ShouldStartWith("A cause is a failure; a success has nothing to carry.");
        }
    }

    [When("a failure, a cancel, a success holding the message {int} and a None of a number are each chained with the code {int}")]
    public void ChainEach(int successMessage, int number)
    {
        var code = UnionParts.Code(number, $"TEST-{number}");
        _chained["failure"] = ((Result<int>)Failure.From(UnionParts.Message(70001))).Chain(code);
        _chained["cancel"] = ((Result<int>)Cancelled.From()).Chain(code);
        _chained["success"] = Result<int>.Succeeded(7, UnionParts.Message(successMessage, "Done on the way")).Chain(code);
        _chained["None"] = Result<int>.NoValue().Chain(code);
    }

    [Then("the failure, the success and the None are failures whose code is {int}")]
    public void ChainedAreFailures(int number)
    {
        foreach (var kind in new[] { "failure", "success", "None" })
        {
            _chained[kind].IsFailure.ShouldBeTrue(kind);
            _chained[kind].Code.ShouldNotBeNull(kind);
            _chained[kind].Code!.Id.ShouldBe(number, kind);
        }
    }

    [Then("the success's failure holds the code's message and then the success's message {int}")]
    public void TheSuccessMessagesFollowTheCode(int successMessage)
    {
        var numbers = _chained["success"].Messages.Select(message => message.ShouldBeAssignableTo<IResultCodedMessage>()!.ResultCode).ToArray();
        numbers.ShouldBe(new int?[] { _chained["success"].Code!.Id, successMessage });
    }

    [Then("the cancel is still a cancel")]
    public void TheCancelStaysACancel() => _chained["cancel"].IsCancelled.ShouldBeTrue();

    [When("a success with the value {string}, a None, a failure and a cancel are each given the detail {string} of {string}")]
    public void GiveDetails(string value, string key, string detail)
    {
        var details = ResultDetails.Create(key, detail);
        Detailed(typeof(Success<string>), Result<string>.Succeeded(value).WithDetails(details), value);
        Detailed(typeof(None), Result<string>.NoValue().WithDetails(details), null);
        Detailed(typeof(Failure), ((Result<string>)Failure.From(UnionParts.Message(70001))).WithDetails(details), null);
        Detailed(typeof(Cancelled), ((Result<string>)Cancelled.From()).WithDetails(details), null);
    }

    [Then("each keeps its kind, the success keeps the value {string}, and each holds the detail {string} of {string}")]
    public void EachKeepsItsKindAndHoldsTheDetail(string value, string key, string detail)
    {
        _detailed.Count.ShouldBe(4);
        _detailed[0].ExpectedHeld.ShouldBe(value);
        foreach (var (expected, read, data, held, expectedHeld) in _detailed)
        {
            read.GetType().ShouldBe(expected);
            data[key].ShouldBe(detail);
            held.ShouldBe(expectedHeld);
        }
    }

    private void Caused(object original, Result caused) => _caused.Add((original, caused.Value!, caused.Messages));

    private void Caused(object original, Result<string> caused) => _caused.Add((original, caused.Value!, caused.Messages));

    private void Detailed(Type expected, Result<string> result, string? expectedHeld)
    {
        result.HasSucceeded(out var held);
        result.Details.ShouldNotBeNull();
        _detailed.Add((expected, result.Value!, result.Details!.Data, held, expectedHeld));
    }
}
