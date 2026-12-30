using Fdw.Messages;
using Fdw.Results.Abstractions;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ResultPassUp.feature (FDW-8212).</summary>
[Binding]
internal sealed class ResultPassUpSteps
{
    private readonly Failure _failure = Failure.From(UnionParts.Message(70001));
    private readonly Cancelled _cancel = Cancelled.From(UnionParts.Message(10992, "The domain's cancel"));
    private readonly List<(object Original, object? PassedUp)> _passed = [];
    private readonly List<Result<int>> _refused = [];
    private Result _none = Result.Succeeded();
    private IGenericMessage _noneMessage = UnionParts.Message(10001);
    private readonly Dictionary<string, (bool Answer, string? Value)> _answers = new(StringComparer.Ordinal);
    private readonly List<(Result Given, IResultStatus Status, IResultCode? Code, IReadOnlyList<IGenericMessage> Messages)> _kept = [];
    private readonly List<(object Original, Result Given)> _unchanged = [];

    [When("a success with the value {string}, a None, a failure and a cancel are each asked whether they have succeeded")]
    public void AskEach(string value)
    {
        Ask("success", Result<string>.Succeeded(value));
        Ask("None", Result<string>.NoValue());
        Ask("failure", _failure);
        Ask("cancel", _cancel);
    }

    [Then("the success answers yes with {string} and the None answers yes with no value")]
    public void SuccessAndNoneAnswerYes(string value)
    {
        _answers["success"].ShouldBe((true, value));
        _answers["None"].ShouldBe((true, (string?)null));
    }

    [Then("the failure and the cancel answer no with no value")]
    public void FailureAndCancelAnswerNo()
    {
        _answers["failure"].ShouldBe((false, (string?)null));
        _answers["cancel"].ShouldBe((false, (string?)null));
    }

    [When("a None of a number is asked whether it has succeeded, and is passed up as a result of text")]
    public void AskANumberNone()
    {
        var none = Result<int>.NoValue();
        _answers["number None"] = (none.HasSucceeded(out _), null);
        PassedUp(none.Value!, none.PassUp<string>().Value);
    }

    [Then("it answers no, and the passed-up result holds the same None")]
    public void NumberNoneAnsweredNo()
    {
        _answers["number None"].ShouldBe((false, (string?)null));
        PassedUpWhole();
    }

    [When("a None, a failure and a cancel of a result of text are each passed up as a result of a number")]
    public void PassUpValued()
    {
        var none = Result<string>.NoValue();
        PassedUp(none.Value!, none.PassUp<int>());
        PassedUp(_failure, ((Result<string>)_failure).PassUp<int>());
        PassedUp(_cancel, ((Result<string>)_cancel).PassUp<int>());
    }

    [When("a failure and a cancel of a result with no value are each passed up as a result of a number")]
    public void PassUpValueless()
    {
        PassedUp(_failure, ((Result)_failure).PassUp<int>());
        PassedUp(_cancel, ((Result)_cancel).PassUp<int>());
    }

    [Then("each passed-up result holds the same object")]
    public void PassedUpWhole()
    {
        _passed.ShouldNotBeEmpty();
        foreach (var (original, passedUp) in _passed)
            passedUp.ShouldBeSameAs(original);
    }

    [When("a success with the value {string} and a success with no value are each passed up as a result of a number")]
    public void PassUpSuccesses(string value)
    {
        _refused.Add(Result<string>.Succeeded(value).PassUp<int>());
        _refused.Add(Result.Succeeded().PassUp<int>());
    }

    [Then("each passed-up result is the failure {int}, which says the success was passed up")]
    public void SuccessesRefused(int number)
    {
        _refused.Count.ShouldBe(2);
        foreach (var refused in _refused)
        {
            var failure = refused.Value as Failure ?? throw new InvalidOperationException("The passed-up result is not a failure.");
            failure.Number.ShouldBe(number);
            failure.Messages.ShouldHaveSingleItem().Message.ShouldContain("was passed up as a result of Int32");
        }
    }

    [When("a success with the value {string} and the code {int}, a None with the code {int}, a failure and a cancel are each given without a value")]
    public void GiveWithoutValue(string value, int successCode, int noneCode)
    {
        var success = Result<string>.Succeeded(value, UnionParts.Code(successCode, $"TEST-{successCode}", isSuccess: true));
        var made = success.Value as Success<string> ?? throw new InvalidOperationException("The success was refused.");
        _kept.Add((success.WithoutValue(), made.Status, made.Code, made.Messages));

        var none = Result<string>.NoValue(UnionParts.Code(noneCode, $"TEST-{noneCode}", isSuccess: true));
        var held = none.Value as None ?? throw new InvalidOperationException("The None was refused.");
        _kept.Add((none.WithoutValue(), held.Status, held.Code, held.Messages));

        _unchanged.Add((_failure, ((Result<string>)_failure).WithoutValue()));
        _unchanged.Add((_cancel, ((Result<string>)_cancel).WithoutValue()));
    }

    [Then("the success and the None are successes with their own status, code and messages")]
    public void KeptAllButTheValue()
    {
        _kept.Count.ShouldBe(2);
        foreach (var (given, status, code, messages) in _kept)
        {
            var success = given.Value as Success ?? throw new InvalidOperationException("The result given without a value is not a success.");
            success.Status.ShouldBeSameAs(status);
            success.Code.ShouldBeSameAs(code);
            success.Messages.ShouldBe(messages);
        }
    }

    [Then("the failure and the cancel are the same objects")]
    public void FailureAndCancelUnchanged()
    {
        _unchanged.Count.ShouldBe(2);
        foreach (var (original, given) in _unchanged)
            given.Value.ShouldBeSameAs(original);
    }

    [When("a None with the message {int}, a failure and a cancel are each passed up from a method with no value")]
    public void PassUpWithNoValue(int number)
    {
        _noneMessage = UnionParts.Message(number);
        _none = Result<string>.NoValue(_noneMessage).PassUp();
        _unchanged.Add((_failure, ((Result<string>)_failure).PassUp()));
        _unchanged.Add((_cancel, ((Result<string>)_cancel).PassUp()));
    }

    [Then("the None is a failure that keeps its message and says that the value is missing")]
    public void NoneIsAFailure()
    {
        var failure = _none.Value as Failure ?? throw new InvalidOperationException("The None passed up is not a failure.");
        failure.Messages.Count.ShouldBe(2);
        failure.Messages[0].ShouldBeSameAs(_noneMessage);
        failure.Messages[1].Code.ShouldBe(MissingValue.Code);
    }

    [When("a success with the value {string} is passed up from a method with no value")]
    public void PassUpASuccess(string value) => _none = Result<string>.Succeeded(value).PassUp();

    [Then("it is the failure {int}")]
    public void ItIsTheFailure(int number) => (_none.Value as Failure ?? throw new InvalidOperationException("It is not a failure.")).Number.ShouldBe(number);

    private void Ask(string name, Result<string> result) => _answers[name] = result.HasSucceeded(out var value) ? (true, value) : (false, value);

    private void PassedUp(object original, Result<int> passedUp) => PassedUp(original, passedUp.Value);

    private void PassedUp(object original, object? passedUp) => _passed.Add((original, passedUp));
}
