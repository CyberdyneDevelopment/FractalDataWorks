using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-10742: a missing failure is read as no value, and every other result as it is.
/// </summary>
public sealed class MissingFailureExtensionsTests
{
    [Fact]
    public void AMissingFailureIsANoneThatKeepsItsMessages()
    {
        Result<string> missing = Failure.From(new GenericMessage(MessageSeverity.Warning, "not here", "SQLTENANT-31001"));

        var read = missing.NoValueWhenMissing();

        read.IsNone.ShouldBeTrue();
        read.CurrentMessage.ShouldBe("not here");
        read.HasSucceeded(out var value).ShouldBeTrue();
        value.ShouldBeNull();
    }

    [Theory]
    [InlineData("SQLTENANT-71001")]
    [InlineData("SQLTENANT-51001")]
    [InlineData(null)]
    public void AnyOtherFailureIsKept(string? code)
    {
        Result<string> broken = Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", code));

        var read = broken.NoValueWhenMissing();

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldBe(broken.Messages);
    }

    [Fact]
    public void ASuccessANoneAndACancelAreKept()
    {
        Result<string> cancelled = Cancelled.From(new GenericMessage("stopped"));

        Result<string>.Succeeded("value").NoValueWhenMissing().HasSucceeded(out var value).ShouldBeTrue();
        value.ShouldBe("value");
        Result<string>.NoValue().NoValueWhenMissing().IsNone.ShouldBeTrue();
        cancelled.NoValueWhenMissing().IsCancelled.ShouldBeTrue();
    }
}
