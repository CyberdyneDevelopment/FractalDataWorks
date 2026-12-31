using System.Linq;
using Fdw.Messages;
using Fdw.Results.Tests.Steps;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-4851: <c>Caused</c> is the failure of a caller that received a failure. It is the cause whole, with the caller's message last,
/// so the cause's messages, code, chain and details survive, and what classifies the failure is still the cause's.
/// </summary>
public sealed class ResultCausedTests
{
    private static readonly GenericMessage Context = new(MessageSeverity.Error, "the key could not be revoked", "USERSENDPOINTS-91045", "Test");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCausesMessagesSurviveInOrderAndTheCallersMessageIsLast()
    {
        Result cause = Failure.From([
            new GenericMessage(MessageSeverity.Error, "vault unreachable", "TEST-71000", "Test"),
            new GenericMessage(MessageSeverity.Error, "the store did not answer", "TEST-71001", "Test"),
        ]);

        var caused = cause.Caused(Context);

        caused.IsFailure.ShouldBeTrue();
        caused.Messages.Select(message => message.Message).ShouldBe(["vault unreachable", "the store did not answer", "the key could not be revoked"]);
        caused.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("TEST-71000");
        cause.Messages.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACodeGivenToAFailureStaysThroughACallersMessageAndReplacesNone()
    {
        var logged = new GenericMessage(MessageSeverity.Error, "the store refused", "TEST-81000", "Test");
        var code = UnionParts.Code(81000, "TEST-81000");

        var coded = Failure.From(logged).WithCode(code);

        coded.Code.ShouldBeSameAs(code);
        coded.Messages.ShouldHaveSingleItem().ShouldBeSameAs(logged);
        coded.Caused(Context).Code.ShouldBeSameAs(code);
        coded.WithCode(UnionParts.Code(71000, "TEST-71000")).Code.ShouldBeSameAs(code);
        Failure.From(logged).WithCode(UnionParts.Code(1, "TEST-1")).Code.ShouldNotBeSameAs(code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCausesCodeChainAndDetailsSurvive()
    {
        var inner = Failure.From(new GenericMessage(MessageSeverity.Error, "row missing", "TEST-31000", "Test"));
        var cause = inner.Chain(UnionParts.Code(71002, "TEST-71002")).WithDetails(ResultDetails.Create("connectionId", "abc"));

        var caused = cause.Caused(Context);

        caused.Code.ShouldBeSameAs(cause.Code);
        caused.Cause.ShouldNotBeNull().Messages.ShouldBeSameAs(inner.Messages);
        caused.Details.ShouldNotBeNull().Data["connectionId"].ShouldBe("abc");
        caused.Messages[^1].Code.ShouldBe("USERSENDPOINTS-91045");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCallersMessageClassifiesTheFailureOnlyWhenTheCauseCarriesNoCode()
    {
        Result caused = Failure.From(new GenericMessage("store failed")).Caused(Context);

        caused.Code.ShouldBeNull();
        caused.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("USERSENDPOINTS-91045");
        caused.Messages[0].Message.ShouldBe("store failed");
    }
}
