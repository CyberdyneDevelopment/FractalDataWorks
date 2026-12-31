using Fdw.Messages;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>
/// A result made through <c>Failure.From</c> or <c>Chain</c> is a failure whatever the severity of its code (FDW-3463). Severity says how loud
/// a log line is; it does not say whether the call succeeded. A quiet code made a failure that read as a success with a default value once.
/// </summary>
public sealed class ResultFailureSeverityTests
{
    private static IResultCode CodeWithSeverity(string severityName, int number)
    {
        var code = new Mock<IResultCode>();
        code.Setup(c => c.Severity).Returns(ResultSeverities.ByName(severityName));
        code.Setup(c => c.Id).Returns(number);
        code.Setup(c => c.Code).Returns("TEST-" + number);
        code.Setup(c => c.Domain).Returns("Test");
        code.Setup(c => c.FormatMessage(It.IsAny<IResultDetails?>())).Returns("Formatted message");
        return code.Object;
    }

    private static void ShouldBeAFailureThatReadsAsOne(Result<int> result, IResultCode code)
    {
        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Code.ShouldBeSameAs(code);
        result.Messages[0].ShouldBeOfType<GenericMessage>().Severity.ShouldBe(MessageSeverity.Error);
    }

    [Theory]
    [InlineData("Trace")]
    [InlineData("Debug")]
    [InlineData("Information")]
    [InlineData("Warning")]
    [InlineData("Error")]
    [InlineData("Critical")]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureMadeFromACodeIsOneWhateverTheSeverity(string severity)
    {
        var code = CodeWithSeverity(severity, 70001);
        var inner = Failure.From(new GenericMessage("inner"));

        ShouldBeAFailureThatReadsAsOne(Failure.From(code), code);
        ShouldBeAFailureThatReadsAsOne(Failure.From(code, NullLogger.Instance), code);
        ShouldBeAFailureThatReadsAsOne(inner.Chain(code), code);
        ShouldBeAFailureThatReadsAsOne(inner.Chain(code, NullLogger.Instance), code);
    }

    [Theory]
    [InlineData("Trace")]
    [InlineData("Debug")]
    [InlineData("Information")]
    [InlineData("Warning")]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessMadeFromAQuietCodeCarriesItsValue(string severity)
    {
        var result = Result<int>.Succeeded(7, CodeWithSeverity(severity, 10001));

        result.HasSucceeded(out var value).ShouldBeTrue();
        value.ShouldBe(7);
        result.Messages[0].ShouldBeOfType<GenericMessage>().Severity.ShouldBe(MessageSeverity.Information);
    }
}
