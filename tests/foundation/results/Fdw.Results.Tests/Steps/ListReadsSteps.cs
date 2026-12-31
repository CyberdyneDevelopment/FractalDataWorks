using System.Collections;
using Fdw.Messages;
using Reqnroll;

namespace Fdw.Results.Tests.Steps;

/// <summary>The steps of ListReads.feature (FDW-8934; ask feefdc1b).</summary>
[Binding]
internal sealed class ListReadsSteps
{
    // Each shape makes a None of its type with the message, answers it with EmptyWhenNone and reads what came back.
    private static readonly Dictionary<string, Func<IGenericMessage, (bool IsSuccess, bool IsNone, int? Count, IReadOnlyList<IGenericMessage> Messages)>> Shapes =
        new(StringComparer.Ordinal)
        {
            ["a string array"] = message => Read(Result<string[]>.NoValue(message).EmptyWhenNone()),
            ["IEnumerable<string>"] = message => Read(Result<IEnumerable<string>>.NoValue(message).EmptyWhenNone()),
            ["IReadOnlyList<string>"] = message => Read(Result<IReadOnlyList<string>>.NoValue(message).EmptyWhenNone()),
            ["IReadOnlyCollection<string>"] = message => Read(Result<IReadOnlyCollection<string>>.NoValue(message).EmptyWhenNone()),
            ["ICollection<string>"] = message => Read(Result<ICollection<string>>.NoValue(message).EmptyWhenNone()),
            ["IList<string>"] = message => Read(Result<IList<string>>.NoValue(message).EmptyWhenNone()),
            ["a non-generic IEnumerable"] = message => Read(Result<IEnumerable>.NoValue(message).EmptyWhenNone()),
            ["a string"] = message => Read(Result<string>.NoValue(message).EmptyWhenNone()),
            ["an int"] = message => Read(Result<int>.NoValue(message).EmptyWhenNone()),
            ["List<string>"] = message => Read(Result<List<string>>.NoValue(message).EmptyWhenNone()),
            ["IReadOnlyDictionary<string, string>"] = message => Read(Result<IReadOnlyDictionary<string, string>>.NoValue(message).EmptyWhenNone()),
        };

    private (bool IsSuccess, bool IsNone, int? Count, IReadOnlyList<IGenericMessage> Messages) _answer;

    [Given(@"^a None of (.+) with the message ""(.+)""$")]
    public void ANoneOf(string shape, string message) => _answer = Shapes[shape](UnionParts.Message(30001, message));

    [Then("EmptyWhenNone answers a success holding no items")]
    public void AnEmptySuccess()
    {
        _answer.IsSuccess.ShouldBeTrue();
        _answer.Count.ShouldBe(0);
    }

    [Then("the answer keeps the message {string}")]
    public void KeepsTheMessage(string message) => _answer.Messages.Select(kept => kept.Message).ShouldContain(message);

    [Then("EmptyWhenNone answers the None as it is")]
    public void StillANone() => _answer.IsNone.ShouldBeTrue();

    [Then("EmptyWhenNone answers a success of a list with its own items, a failure as a failure and a cancel as a cancel")]
    public static void OthersAsTheyAre()
    {
        Result<IReadOnlyList<string>>.Succeeded(["kept"]).EmptyWhenNone().HasSucceeded(out var items).ShouldBeTrue();
        items.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe("kept");

        Result<IReadOnlyList<string>> failed = Failure.From(UnionParts.Message(70001));
        failed.EmptyWhenNone().IsFailure.ShouldBeTrue();

        Result<IReadOnlyList<string>> cancelled = Cancelled.From(UnionParts.Message(10992, "The domain's cancel"));
        cancelled.EmptyWhenNone().IsCancelled.ShouldBeTrue();
    }

    private static (bool IsSuccess, bool IsNone, int? Count, IReadOnlyList<IGenericMessage> Messages) Read<T>(Result<T> answer)
        => (answer.IsSuccess, answer.IsNone, answer.HasSucceeded(out var value) && value is IEnumerable items ? items.Cast<object?>().Count() : null, answer.Messages);
}
