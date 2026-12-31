using Fdw.Messages;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using Xunit;

namespace Fdw.Web.RestEndpoints.Tests;

/// <summary>
/// ResultHttpStatusMapper on the result unions (FDW-8212): a union is mapped from the same parts as a 1.x result (its own code, its code
/// chain, its details, its failure messages), so a failure or a cancel moved to the unions answers a request exactly as it did on 1.x.
/// </summary>
public class ResultHttpStatusMapperUnionTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Unit")]
    public void AFailureFromAMessageAnswersAsTheOneOnOneDotX()
    {
        var message = GenericMessage.Create(MessageSeverity.Error, "The row is not there", "TEST-30001", "Tests", 30001);

        var expected = ResultHttpStatusMapper.Map(Failure.From(message), Context());

        Same(expected, ResultHttpStatusMapper.Map((Result)Failure.From(message), Context()));
        Same(expected, ResultHttpStatusMapper.Map((Result<string>)Failure.From(message), Context()));
        Same(expected, ResultHttpStatusMapper.Map((Unsuccessful)Failure.From(message), Context()));
        expected.StatusCode.ShouldBe(404);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Unit")]
    public void ACancelAnswersAsTheOneOnOneDotX()
    {
        var expected = ResultHttpStatusMapper.Map(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult(), Context());

        Same(expected, ResultHttpStatusMapper.Map((Result)Cancelled.From(), Context()));
        Same(expected, ResultHttpStatusMapper.Map((Unsuccessful)Cancelled.From(), Context()));
        expected.StatusCode.ShouldBe(499);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Unit")]
    public void AFailureCaseIsAnsweredWithoutACast()
    {
        var message = GenericMessage.Create(MessageSeverity.Error, "The row is not there", "TEST-30001", "Tests", 30001);

        var answer = ResultHttpStatusMapper.Answer(Failure.From(message), Context());

        answer.ShouldBeAssignableTo<IStatusCodeHttpResult>()!.StatusCode.ShouldBe(404);
        ResultHttpStatusMapper.Map(Failure.From(message), Context()).StatusCode.ShouldBe(404);
        ResultHttpStatusMapper.Map(Cancelled.From(), Context()).StatusCode.ShouldBe(499);
    }

    private static DefaultHttpContext Context() => new() { TraceIdentifier = "test-trace" };

    private static void Same((int StatusCode, ProblemDetails Response) expected, (int StatusCode, ProblemDetails Response) actual)
    {
        actual.StatusCode.ShouldBe(expected.StatusCode);
        actual.Response.Title.ShouldBe(expected.Response.Title);
        actual.Response.Detail.ShouldBe(expected.Response.Detail);
        actual.Response.Extensions["code"].ShouldBe(expected.Response.Extensions["code"]);
        actual.Response.Extensions["isRetryable"].ShouldBe(expected.Response.Extensions["isRetryable"]);
    }
}
