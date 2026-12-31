using Fdw.Messages;
using Fdw.Results.Tests.Steps;

namespace Fdw.Results.Tests;

/// <summary>
/// The messages a result holds: the ones it was made from, in order, the last of them its current message.
/// </summary>
public sealed class ResultMessagesTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessMadeWithNoMessageHoldsNone()
    {
        Result.Succeeded().Messages.ShouldBeEmpty();
        Result.Succeeded().CurrentMessage.ShouldBeNull();
        Result<int>.Succeeded(3).CurrentMessage.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AResultHoldsItsMessagesInOrderAndItsCurrentMessageIsTheLast()
    {
        IGenericMessage[] messages = [UnionParts.Message(70001, "first"), UnionParts.Message(70002, "second"), UnionParts.Message(70003, "third")];

        foreach (var result in new Result[] { Result.Succeeded(messages), Result<int>.Succeeded(3, messages).WithoutValue(), Failure.From(messages) })
        {
            result.Messages.ShouldBe(messages);
            result.CurrentMessage.ShouldBe("third");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessHoldsTheValueItWasMadeFrom()
    {
        var value = new List<string> { "a", "b" };

        Result<IReadOnlyList<string>>.Succeeded(value).HasSucceeded(out var held).ShouldBeTrue();

        held.ShouldBeSameAs(value);
    }
}
