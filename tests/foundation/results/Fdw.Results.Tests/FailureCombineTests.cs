using System;
using System.Globalization;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-9069: several failed results become one failure that keeps, for each coded failure that writes text for the caller, that text, so an answer can list every refusal
/// with its own code and text. Flattening each result's messages kept the code and lost the text.
/// </summary>
public sealed class FailureCombineTests
{
    private static IResultCode CodeThat(string code, string? clientText)
    {
        var severity = new Mock<IResultSeverity>();
        severity.Setup(s => s.IsSuccess).Returns(false);
        var resultCode = new Mock<IResultCode>();
        resultCode.Setup(c => c.Severity).Returns(severity.Object);
        resultCode.Setup(c => c.Code).Returns(code);
        resultCode.Setup(c => c.Id).Returns(int.Parse(code.Split('-')[1], CultureInfo.InvariantCulture));
        resultCode.Setup(c => c.Domain).Returns("Test");
        resultCode.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("written for the log " + code);
        resultCode.Setup(c => c.FormatClientMessage(It.IsAny<IResultDetails?>())).Returns(clientText);
        return resultCode.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EachCodedFailureThatWritesTextForTheCallerKeepsItInOrder()
    {
        var combined = Failure.Combine([
            Failure.From(CodeThat("TEST-20021", "the target is archived")),
            Failure.From(CodeThat("TEST-20022", "the kind cannot be promoted")),
        ]);

        combined.Messages.Select(message => message.Code).ShouldBe(["TEST-20021", "TEST-20022"]);
        combined.Messages.OfType<IClientMessage>().Select(message => message.ClientText).ShouldBe(["the target is archived", "the kind cannot be promoted"]);
        combined.Messages.Select(message => message.Message).ShouldBe(["written for the log TEST-20021", "written for the log TEST-20022"]);
        ((Result)combined).FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("TEST-20021");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ACodeThatWritesNothingForTheCallerKeepsItsPlainMessage()
    {
        var combined = Failure.Combine([Failure.From(CodeThat("TEST-71000", null))]);

        combined.Messages.ShouldHaveSingleItem().ShouldNotBeAssignableTo<IClientMessage>();
        combined.Messages[0].Code.ShouldBe("TEST-71000");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AFailureWithNoCodeKeepsItsMessagesAsTheyAre()
    {
        var own = new GenericMessage(MessageSeverity.Error, "store failed", "TEST-71001", "Test");

        var combined = Failure.Combine([Failure.From(own)]);

        combined.Messages.ShouldHaveSingleItem().ShouldBeSameAs(own);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ACodedFailureAndAMessageFailureAreCombinedInTheOrderGiven()
    {
        var own = new ClientMessage(MessageSeverity.Error, "for the log", "TEST-20030", "Test", "for the caller");

        var combined = Failure.Combine([Failure.From(own), Failure.From(CodeThat("TEST-20031", "the second"))]);

        combined.Messages.Select(message => message.Code).ShouldBe(["TEST-20030", "TEST-20031"]);
        combined.Messages.OfType<IClientMessage>().Select(message => message.ClientText).ShouldBe(["for the caller", "the second"]);
    }
}
