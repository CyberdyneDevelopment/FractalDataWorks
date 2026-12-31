using Fdw.Results.Abstractions;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ResultCodeReads.feature (FDW-8212).</summary>
[Binding]
internal sealed class ResultCodeReadsSteps
{
    private readonly Dictionary<string, List<int?>> _codes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(IResultCategory? Category, bool IsMissing)>> _categories = new(StringComparer.Ordinal);
    private readonly List<(int? FailureResultCode, int? CancelledResultCode, IReadOnlyList<FailureMessage> FailureMessages, FailureMessage? FirstFailureMessage)> _reads = [];

    [When("a failure holding the messages {int}, {int} and {int} is read as a result with no value, a result of text and an unsuccessful result")]
    public void ReadAFailure(int progress, int first, int second)
    {
        var failure = Failure.From([UnionParts.Message(progress), UnionParts.Message(first), UnionParts.Message(second)]);
        ReadEachUnion(failure, failure, failure);
    }

    [When("a cancel is read as a result with no value, a result of text and an unsuccessful result")]
    public void ReadACancel()
    {
        var cancel = Cancelled.From(UnionParts.Message(10992, "The domain's cancel"));
        ReadEachUnion(cancel, cancel, cancel);
    }

    [When("a success with the value {string}, a success with no value and a None are read")]
    public void ReadSuccesses(string value)
    {
        Add(Result<string>.Succeeded(value));
        Add(Result.Succeeded());
        Add(Result<string>.NoValue());
    }

    [Then("each read gives the failure code {int}, the failure messages {int} and {int}, the first failure message {int} and no cancel code")]
    public void EachGivesTheFailure(int code, int first, int second, int firstMessage)
    {
        _reads.Count.ShouldBe(3);
        foreach (var read in _reads)
        {
            read.FailureResultCode.ShouldBe(code);
            read.FailureMessages.Select(message => message.Number).ToArray().ShouldBe(new[] { first, second });
            read.FirstFailureMessage.ShouldNotBeNull();
            read.FirstFailureMessage!.Number.ShouldBe(firstMessage);
            read.CancelledResultCode.ShouldBeNull();
        }
    }

    [Then("each read gives the cancel code {int}, no failure code and no failure message")]
    public void EachGivesTheCancel(int code)
    {
        _reads.Count.ShouldBe(3);
        foreach (var read in _reads)
        {
            read.CancelledResultCode.ShouldBe(code);
            read.FailureResultCode.ShouldBeNull();
            read.FailureMessages.ShouldBeEmpty();
            read.FirstFailureMessage.ShouldBeNull();
        }
    }

    [Then("each read gives no failure code, no cancel code and no failure message")]
    public void EachGivesNothing()
    {
        _reads.Count.ShouldBe(3);
        foreach (var read in _reads)
        {
            read.FailureResultCode.ShouldBeNull();
            read.CancelledResultCode.ShouldBeNull();
            read.FailureMessages.ShouldBeEmpty();
            read.FirstFailureMessage.ShouldBeNull();
        }
    }

    [When("the dispatch code of a failure holding the message {int}, a cancel and a success is read through each union that can hold them")]
    public void ReadDispatchCodes(int number)
    {
        var failure = Failure.From(UnionParts.Message(number));
        var cancel = Cancelled.From();
        _codes["failure"] = [((Result)failure).ResultCode(), ((Result<string>)failure).ResultCode(), ((Unsuccessful)failure).ResultCode()];
        _codes["cancel"] = [((Result)cancel).ResultCode(), ((Result<string>)cancel).ResultCode(), ((Unsuccessful)cancel).ResultCode()];
        _codes["success"] = [Result.Succeeded().ResultCode(), Result<string>.Succeeded("text").ResultCode(), Result<string>.NoValue().ResultCode()];
    }

    [Then("the failure gives {int}, the cancel gives {int} and the success gives none")]
    public void DispatchCodesRead(int failureCode, int cancelCode)
    {
        _codes["failure"].ShouldAllBe(code => code == failureCode);
        _codes["cancel"].ShouldAllBe(code => code == cancelCode);
        _codes["success"].ShouldAllBe(code => code == null);
    }

    [When("the category of a failure holding the message {int} and of a cancel is read through each union that can hold them")]
    public void ReadCategories(int number)
    {
        var failure = Failure.From(UnionParts.Message(number));
        var cancel = Cancelled.From();
        _categories["failure"] =
        [
            (FailureCategory.Of((Result)failure), FailureCategory.IsMissing((Result)failure)),
            (FailureCategory.Of((Result<string>)failure), FailureCategory.IsMissing((Result<string>)failure)),
            (FailureCategory.Of((Unsuccessful)failure), FailureCategory.IsMissing((Unsuccessful)failure)),
        ];
        _categories["cancel"] =
        [
            (FailureCategory.Of((Result)cancel), FailureCategory.IsMissing((Result)cancel)),
            (FailureCategory.Of((Result<string>)cancel), FailureCategory.IsMissing((Result<string>)cancel)),
            (FailureCategory.Of((Unsuccessful)cancel), FailureCategory.IsMissing((Unsuccessful)cancel)),
        ];
    }

    [Then("the failure is in the Missing category and is missing, and the cancel has no category and is not missing")]
    public void CategoriesRead()
    {
        _categories["failure"].ShouldAllBe(read => ReferenceEquals(read.Category, ResultCategories.Missing) && read.IsMissing);
        _categories["cancel"].ShouldAllBe(read => read.Category == null && !read.IsMissing);
    }

    private void ReadEachUnion(Result plain, Result<string> valued, Unsuccessful unsuccessful)
    {
        Add(plain);
        Add(valued);
        _reads.Add((unsuccessful.FailureResultCode(), unsuccessful.CancelledResultCode(), unsuccessful.FailureMessages(), unsuccessful.FirstFailureMessage()));
    }

    private void Add(Result result) =>
        _reads.Add((result.FailureResultCode(), result.CancelledResultCode(), result.FailureMessages(), result.FirstFailureMessage()));

    private void Add(Result<string> result) =>
        _reads.Add((result.FailureResultCode(), result.CancelledResultCode(), result.FailureMessages(), result.FirstFailureMessage()));
}
