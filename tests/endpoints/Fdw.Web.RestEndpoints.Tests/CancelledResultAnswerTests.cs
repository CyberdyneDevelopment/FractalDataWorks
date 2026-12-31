using Fdw.Messages;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Fdw.Web.RestEndpoints.Tests;

/// <summary>
/// FDW-6063: a cancelled result answers 499 with the cancelled text, read from the ResultTypes option for its code (CancelledResultType),
/// with no cancelled case in the mapper. Before, band 1's category (Success, 200, not a failure) sent it to the 500 default.
/// </summary>
public sealed class CancelledResultAnswerTests
{
    private static DefaultHttpContext Context() => new() { TraceIdentifier = "cancel-trace" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ACancelBuiltFromTheCodeAnswers499WithTheCancelledText()
    {
        var (status, response) = ResultHttpStatusMapper.Map(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult(), Context());

        status.ShouldBe(499);
        response.Status.ShouldBe(499);
        response.Title.ShouldBe(CancelledResult.ClientMessage);
        response.Detail.ShouldBe(CancelledResult.ClientMessage);
        response.Extensions["code"].ShouldBe("RESULTS-10010");
        response.Extensions["isRetryable"].ShouldBe(false);
        response.Extensions["referenceId"].ShouldBe("cancel-trace");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ACancelBuiltFromADomainMessageAnswers499AndNeverShowsTheLogLine()
    {
        var cancelled = Cancelled.From(new GenericMessage(MessageSeverity.Information, "run 42 stopped by its caller", "PIPELINES-10992", "Test", 10992));

        var (status, response) = ResultHttpStatusMapper.Map(cancelled, Context());

        status.ShouldBe(499);
        response.Detail.ShouldBe(CancelledResult.ClientMessage);
        response.Detail.ShouldNotBeNull().ShouldNotContain("run 42");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ATypedCancelPassedUpWithACallersMessageStillAnswers499()
    {
        var received = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();
        var passedUp = ResultTypes.ByCode(received.ResultCode()).Process<string>(
            received,
            new ResultContext(new GenericMessage(MessageSeverity.Error, "the export was stopped", "TEST-40001", "Test", 40001), null));

        var (status, _) = ResultHttpStatusMapper.Map(passedUp, Context());

        passedUp.IsCancelled.ShouldBeTrue();
        status.ShouldBe(499);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AnAnswerResultForACancelIs499()
    {
        var answer = ResultHttpStatusMapper.Answer(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult(), Context());

        answer.ShouldBeAssignableTo<IStatusCodeHttpResult>().ShouldNotBeNull().StatusCode.ShouldBe(499);
    }
}
