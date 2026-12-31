using System.Collections.Generic;
using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary><c>LogAndEnd</c> logs the reason of a failure or a cancel, and nothing for any other result (FDW-10707).</summary>
public sealed class ResultLogAndEndTests
{
    private readonly List<string> _logged = [];

    private IGenericMessage Log(IGenericMessage reason)
    {
        _logged.Add(reason.Message);
        return reason;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureIsLoggedWithItsLastMessage()
    {
        Result failed = Failure.From([
            new GenericMessage(MessageSeverity.Error, "vault unreachable", "TEST-71000", "Test"),
            new GenericMessage(MessageSeverity.Error, "the rollback failed", "TEST-71001", "Test"),
        ]);

        failed.LogAndEnd(Log);
        failed.PassUp<int>().LogAndEnd(Log);

        _logged.ShouldBe(["the rollback failed", "the rollback failed"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACancelIsLogged()
    {
        Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult().LogAndEnd(Log);
        Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>().LogAndEnd(Log);

        _logged.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessAndANoneLogNothing()
    {
        Result.Succeeded().LogAndEnd(Log);
        Result<int>.Succeeded(1).LogAndEnd(Log);
        Result<int>.NoValue().LogAndEnd(Log);

        _logged.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AnUnsuccessfulResultExceptionCarriesTheRefusal()
    {
        Result failed = Failure.From(new GenericMessage(MessageSeverity.Error, "refused", "TEST-61000", "Test"));

        var raised = new UnsuccessfulResultException(failed);

        raised.Message.ShouldBe("refused");
        raised.Refusal.ShouldNotBeNull().Messages.ShouldBeSameAs(failed.Messages);
    }
}
