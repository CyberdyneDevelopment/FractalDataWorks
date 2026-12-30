using System.Runtime.CompilerServices;
using Fdw.Messages;
using Fdw.Results.Abstractions;
using Fdw.Results.UnionOnNetStandard;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ResultUnions.feature (FDW-8210).</summary>
[Binding]
internal sealed class ResultUnionsSteps
{
    private readonly IResultCode _refusedCode = UnionParts.Code(70003, "TEST-70003");
    private readonly Dictionary<string, Func<Result<string>>> _made;

    private Failure _failure = Failure.From(UnionParts.Message(70001));
    private Cancelled _cancel = Cancelled.From(UnionParts.Message(10992, "The domain's cancel"));
    private Failure? _chained;
    private Unsuccessful? _afterFailure;
    private Unsuccessful? _afterCancel;
    private Result<string>? _result;
    private Result<int>? _passedFailure;
    private Result<int>? _passedCancel;
    private Result<int>? _passedNone;
    private Result<string>? _none;
    private IResultCode? _noneCode;
    private Result<IComparable>? _noneAsInterface;
    private Result<IComparable>? _asInterface;
    private IResultType? _byNumber;
    private IResultType? _byResultCode;
    private string? _circle;
    private string? _square;
    private bool _isUnion;
    private Result<Shape>? _found;
    private Result<Signal>? _signal;
    private IResultCode? _loggedCode;
    private IResultCode? _refusedLog;
    private Unsuccessful? _fromCode;

    public ResultUnionsSteps() =>
        _made = new Dictionary<string, Func<Result<string>>>(StringComparer.Ordinal)
        {
            ["a failure message numbered below 20000"] = () => Failure.From(UnionParts.Message(10500)),
            ["a failure code numbered below 20000"] = () => Failure.From(UnionParts.Code(10500, "TEST-10500")),
            ["a failure message with no text"] = () => Failure.From(UnionParts.Message(70001, string.Empty)),
            ["no failure messages"] = () => Failure.From(Array.Empty<IGenericMessage>()),
            ["the cancelled code as a success"] = () => Result<string>.Succeeded("value", ResultsResultCodes.ByName("Cancelled")),
            ["a failure status as a success"] = () => Result<string>.Succeeded("value", ResultStatuses.ByName("Failure")),
            ["a null value as a success"] = () => Result<string>.Succeeded(null!),
            ["a success code whose severity is not a success"] = () => Result<string>.Succeeded("value", _refusedCode),
            ["the cancelled code as a None"] = () => Result<string>.NoValue(ResultsResultCodes.ByName("Cancelled")),
            ["a failure status as a None"] = () => Result<string>.NoValue(ResultStatuses.ByName("Failure")),
            ["a None code whose severity is not a success"] = () => Result<string>.NoValue(_refusedCode),
        };

    [When("^a result is made from (.*)$")]
    public void Make(string what) => _result = _made[what]();

    [Then("the made result is a failure numbered {int}")]
    public void MadeFailure(int number)
    {
        Made.IsFailure.ShouldBeTrue();
        Made.IsSuccess.ShouldBeFalse();
        FailureOf(Made).Number.ShouldBe(number);
    }

    [Then("the made failure has the code it was made from")]
    public void MadeFailureCode() => FailureOf(Made).Code.ShouldBeSameAs(_refusedCode);

    [Given("a failure numbered {int}")]
    public void GivenFailure(int number) => _failure = Failure.From(UnionParts.Message(number));

    [Given("a cancel with its domain's own message")]
    public void GivenCancel() => _cancel = Cancelled.From(UnionParts.Message(10992, "The domain's cancel"));

    [When("it is chained under the code {int}")]
    public void ChainFailure(int number) => _chained = _failure.Chain(UnionParts.Code(number, $"TEST-{number}"));

    [Then("the chained failure has the number {int}, and its root cause has the number {int}")]
    public void ChainedNumbers(int number, int root)
    {
        Chained.Number.ShouldBe(number);
        Chained.RootCause.Number.ShouldBe(root);
        Chained.CodeChain.Select(code => code.Id).ShouldBe(new[] { number });
    }

    [Then("the chained failure has the code's message first and the first failure's message last")]
    public void ChainedMessages()
    {
        Chained.Messages.Count.ShouldBe(2);
        Chained.Messages[0].Message.ShouldBe("The text of TEST-70002");
        Chained.Messages[1].ShouldBeSameAs(_failure.Messages[0]);
    }

    [When("the cancel is chained under the code {int}")]
    public void ChainCancel(int number) => _afterCancel = _cancel.Chain(UnionParts.Code(number, $"TEST-{number}"));

    [Then("it is still a cancel with the code {int}")]
    public void StillACancel(int code) => CancelOf(_afterCancel).Code.Id.ShouldBe(code);

    [Then("its last message is {string}")]
    public void LastCancelMessage(string text) => CancelOf(_afterCancel).CurrentMessage.ShouldBe(text);

    [Then("that last message has no number")]
    public void LastCancelMessageHasNoNumber() =>
        CancelOf(_afterCancel).Messages[^1].ShouldBeAssignableTo<IResultCodedMessage>().ShouldNotBeNull().ResultCode.ShouldBeNull();

    [When("each is chained under the code {int}")]
    public void ChainEach(int number)
    {
        var code = UnionParts.Code(number, $"TEST-{number}");
        _afterFailure = (Unsuccessful)_failure.Chain(code);
        _afterCancel = _cancel.Chain(code);
    }

    [Then("each answers the failure {int}")]
    public void EachAnswers(int number)
    {
        FailureOf(_afterFailure).Number.ShouldBe(number);
        FailureOf(_afterCancel).Number.ShouldBe(number);
    }

    [When("the caller adds the message {string} to each")]
    public void AddToEach(string text)
    {
        var message = UnionParts.Message(80001, text);
        _afterFailure = (Unsuccessful)_failure.Caused(message);
        _afterCancel = (Unsuccessful)_cancel.Caused(message);
    }

    [Then("the last message of each is {string}")]
    public void LastMessageOfEach(string text)
    {
        FailureOf(_afterFailure).CurrentMessage.ShouldBe(text);
        CancelOf(_afterCancel).CurrentMessage.ShouldBe(text);
    }

    [Then("the failure still has the number {int} and the cancel is still a cancel")]
    public void EachKeepsItsCase(int number)
    {
        FailureOf(_afterFailure).Number.ShouldBe(number);
        CancelOf(_afterCancel).Code.Id.ShouldBe(CancelledResult.ResultCode);
    }

    [When("a failure and a cancel are each chained with a logger under the codes {int} and {int}")]
    public void ChainWithLogger(int number, int refused)
    {
        _loggedCode = UnionParts.Code(number, $"TEST-{number}");
        _refusedLog = UnionParts.Code(refused, $"TEST-{refused}");
        foreach (var code in new[] { _loggedCode, _refusedLog })
        {
            _failure.Chain(code, NullLogger.Instance);
            _cancel.Chain(code, NullLogger.Instance);
        }
    }

    [Then("the code {int} was logged {int} times and the code {int} was logged {int} times")]
    public void Logged(int number, int times, int refused, int refusedTimes)
    {
        _loggedCode.ShouldNotBeNull().Id.ShouldBe(number);
        _refusedLog.ShouldNotBeNull().Id.ShouldBe(refused);
        Mock.Get(_loggedCode).Verify(code => code.Log(It.IsAny<ILogger>(), It.IsAny<IResultDetails?>()), Times.Exactly(times));
        Mock.Get(_refusedLog).Verify(code => code.Log(It.IsAny<ILogger>(), It.IsAny<IResultDetails?>()), Times.Exactly(refusedTimes));
    }

    [When("the details {string} of {int}, {string} of {int} and then {string} of {int} are added to each")]
    public void AddDetails(string first, int one, string second, int two, string again, int three)
    {
        _afterFailure = (Unsuccessful)_failure
            .WithDetails(ResultDetails.Create(first, one, second, two)).WithDetails(ResultDetails.Create(again, three));
        _afterCancel = (Unsuccessful)_cancel
            .WithDetails(ResultDetails.Create(first, one, second, two)).WithDetails(ResultDetails.Create(again, three));
    }

    [Then("each has {string} of {int} and {string} of {int}")]
    public void EachHasDetails(string first, int one, string second, int two)
    {
        foreach (var details in new[] { FailureOf(_afterFailure).Details, CancelOf(_afterCancel).Details })
        {
            var data = details.ShouldNotBeNull().Data;
            data.Count.ShouldBe(2);
            data[first].ShouldBe(one);
            data[second].ShouldBe(two);
        }
    }

    [When("a cancel is made from the domain code {int} {string}")]
    public void CancelFromCode(int number, string code) => _fromCode = Cancelled.From(UnionParts.Code(number, code));

    [Then("it is a cancel with the cancelled code, whose only message has the code {string}")]
    public void CancelKeepsDomainText(string code)
    {
        var cancel = CancelOf(_fromCode);
        cancel.Code.Id.ShouldBe(CancelledResult.ResultCode);
        cancel.Messages.ShouldHaveSingleItem().Code.ShouldBe(code);
    }

    [Then("the made cancel is the failure {int}")]
    public void CancelRefused(int number) => FailureOf(_fromCode).Number.ShouldBe(number);

    [When("a None is made from the code {int}")]
    public void MakeNone(int number)
    {
        _noneCode = UnionParts.Code(number, $"TEST-{number}", isSuccess: true);
        _none = Result<string>.NoValue(_noneCode);
    }

    [Then("it is a None, and not a success, a failure or a cancel")]
    public void IsANone()
    {
        var none = MadeNone;
        none.IsNone.ShouldBeTrue();
        none.IsSuccess.ShouldBeFalse();
        none.IsFailure.ShouldBeFalse();
        none.IsCancelled.ShouldBeFalse();
    }

    [Then("it has the same code object and the code's message")]
    public void NoneKeepsItsCode()
    {
        var none = MadeNone is None held ? held : throw new InvalidOperationException("The result is not a None.");
        none.Code.ShouldBeSameAs(_noneCode);
        none.Messages.ShouldHaveSingleItem().Code.ShouldBe(_noneCode.ShouldNotBeNull().Code);
        MadeNone.CurrentMessage.ShouldBe($"The text of {_noneCode.Code}");
    }

    [When("a method of another type passes up a None, a failure and a cancel")]
    public void PassUp()
    {
        _none = Result<string>.NoValue();
        _passedNone = LengthOf(MadeNone);
        _passedFailure = LengthOf(_failure);
        _passedCancel = LengthOf(_cancel);
    }

    [When("a None is given as a result of IComparable")]
    public void NoneAsInterface()
    {
        _none = Result<string>.NoValue();
        _noneAsInterface = MadeNone.As<string, IComparable>();
    }

    [Then("that result holds the same None")]
    public void SameNone()
    {
        var result = _noneAsInterface ?? throw new InvalidOperationException("No None was given as another type.");
        (result is None given ? given : null).ShouldNotBeNull().ShouldBeSameAs(MadeNone is None made ? made : null);
    }

    [Then("each result holds the same object that was passed up")]
    public void PassedUpWhole()
    {
        var failure = _passedFailure ?? throw new InvalidOperationException("No failure was passed up.");
        var cancel = _passedCancel ?? throw new InvalidOperationException("No cancel was passed up.");
        (failure is Failure passedFailure ? passedFailure : null).ShouldBeSameAs(_failure);
        (cancel is Cancelled passedCancel ? passedCancel : null).ShouldBeSameAs(_cancel);
        var none = _passedNone ?? throw new InvalidOperationException("No None was passed up.");
        (none is None passedNone ? passedNone : null).ShouldNotBeNull().ShouldBeSameAs(MadeNone is None made ? made : null);
    }

    [When("a success with the value {string} is given as a result of IComparable")]
    public void AsInterface(string value) => _asInterface = Result<string>.Succeeded(value).As<string, IComparable>();

    [Then("the result carries the same value")]
    public void SameValue()
    {
        var result = _asInterface ?? throw new InvalidOperationException("No result was given as another type.");
        (result is Success<IComparable> success ? success.Value : null).ShouldBe("text");
    }

    [When("the option for a failure numbered {int} is found by its Number and by the result's ResultCode")]
    public void FindOption(int number)
    {
        var message = UnionParts.Message(number);
        _byNumber = ResultTypes.ByCode(Failure.From(message).Number);
        _byResultCode = ResultTypes.ByCode(((Result)Failure.From(message)).ResultCode());
    }

    [Then("both find the same option")]
    public void SameOption()
    {
        _byNumber.ShouldNotBeNull().ShouldBeSameAs(_byResultCode);
        _byNumber.ShouldNotBeSameAs(ResultTypes.NotFound);
    }

    [When("this project returns a green signal of its own in a result")]
    public void ReturnSignal()
    {
        Signal signal = new Green();
        _signal = Result<Signal>.Succeeded(signal);
    }

    [Then("it reads the signal as {string}")]
    public void ReadSignal(string expected)
    {
        var result = _signal ?? throw new InvalidOperationException("The scenario returned no signal.");
        (result is Success<Signal> success ? NameOf(success.Value) : null).ShouldBe(expected);
    }

    [Then("its signal and the package's shape are the same kind of union")]
    public static void SameKindOfUnion()
    {
        typeof(IUnion).IsAssignableFrom(typeof(Signal)).ShouldBeTrue();
        typeof(IUnion).IsAssignableFrom(typeof(Shape)).ShouldBeTrue();
    }

    [When("that package makes, describes and returns a shape of its own")]
    public void UseThePackage()
    {
        Shape circle = new Circle();
        Shape square = new Square();
        _circle = Shapes.Describe(circle);
        _square = Shapes.Describe(square);
        _isUnion = Shapes.IsUnion(circle);
        _found = Shapes.Found(square);
    }

    [Then("it describes the circle as {string} and the square as {string}")]
    public void Described(string circle, string square)
    {
        _circle.ShouldBe(circle);
        _square.ShouldBe(square);
    }

    [Then("it finds that the shape is a union")]
    public void IsAUnion() => _isUnion.ShouldBeTrue();

    [Then("this project reads the shape from the package's result")]
    public void ReadTheShape()
    {
        var found = _found ?? throw new InvalidOperationException("The package returned no result.");
        CaseOf(found).ShouldBe("square");
    }

    [Then("the union types come from the runtime")]
    public static void WhereTheTypesAre()
    {
        var expected = typeof(object).Assembly;
        typeof(IUnion).Assembly.ShouldBe(expected);
        typeof(UnionAttribute).Assembly.ShouldBe(expected);
    }

    private Result<string> Made => _result ?? throw new InvalidOperationException("The scenario made no result.");

    private Result<string> MadeNone => _none ?? throw new InvalidOperationException("The scenario made no None.");

    private Failure Chained => _chained ?? throw new InvalidOperationException("The scenario chained no failure.");

    // Why no default arm in these switches: the strict build fails on CS8509 unless the compiler reads Fdw.Results' unions, and the package's own
    // union, as unions from this assembly, and sees that every case is handled.
    private static Result<int> LengthOf(Result<string> received) => received switch
    {
        Success<string> success => Result<int>.Succeeded(success.Value.Length),
        None none => none,
        Failure failure => failure,
        Cancelled cancelled => cancelled,
    };

    private static string CaseOf(Result<Shape> result) => result switch
    {
        Success<Shape> success => NameOf(success.Value),
        None => "none",
        Failure => "failure",
        Cancelled => "cancel",
    };

    private static string NameOf(Signal signal) => signal switch
    {
        Red => "red",
        Green => "green",
    };

    private static string NameOf(Shape shape) => shape switch
    {
        Circle => "circle",
        Square => "square",
    };

    private static Failure FailureOf(Result<string> result) =>
        result is Failure failure ? failure : throw new InvalidOperationException("The result is not a failure.");

    private static Failure FailureOf(Unsuccessful? unsuccessful)
    {
        var held = unsuccessful ?? throw new InvalidOperationException("The scenario has no failure or cancel yet.");
        return held is Failure failure ? failure : throw new InvalidOperationException("It is not a failure.");
    }

    private static Cancelled CancelOf(Unsuccessful? unsuccessful)
    {
        var held = unsuccessful ?? throw new InvalidOperationException("The scenario has no failure or cancel yet.");
        return held is Cancelled cancelled ? cancelled : throw new InvalidOperationException("It is not a cancel.");
    }
}
