using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Results.Tests;

/// <summary>
/// A failed result always carries a message, and <see cref="ResultReasons.FailureReason(Result)"/> reads it, so no reader
/// supplies a default message (FDW-3580).
/// </summary>
public class FailureMessageTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FailureReasonIsTheLastMessageOfAFailureWithItsCode()
    {
        Result result = Failure.From([
            new GenericMessage(MessageSeverity.Error, "the connection 'Main' was refused", "CONN-71001"),
            new GenericMessage(MessageSeverity.Error, "the data store could not be read", "DATA-71002"),
        ]);

        var reason = result.FailureReason();

        reason.Message.ShouldBe("the data store could not be read");
        reason.Code.ShouldBe("DATA-71002");
        reason.Message.ShouldBe(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureWithoutAMessageCarriesTheNamedUnstatedFailure()
    {
        ((Result)Failure.From([])).FailureReason().Code.ShouldBe(UnstatedFailure.Code);
        ((Result<int>)Failure.From(new GenericMessage(MessageSeverity.Error, string.Empty, "EMPTY-71003"))).FailureReason().Code.ShouldBe(UnstatedFailure.Code);
    }
}
