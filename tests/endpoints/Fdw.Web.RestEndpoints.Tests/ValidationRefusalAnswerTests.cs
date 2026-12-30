using System.Collections.Generic;
using System.Linq;
using FluentValidation.Results;
using Fdw.Results;
using Fdw.Validation;
using Fdw.Validation.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Web.RestEndpoints.Tests;

/// <summary>
/// A request FluentValidation refused, turned into a result with <c>ToResult</c>, is answered 400 with the failed rules as the
/// reason (FDW-3539). It was a 500 UNKNOWN_ERROR, because the refusal's message code "VALIDATION" carried no number.
/// </summary>
public sealed class ValidationRefusalAnswerTests
{
    private static ValidationResult Refused() => new(
    [
        new ValidationFailure("Name", "Name is required"),
        new ValidationFailure("Port", "Port must be greater than 0"),
    ]);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ARefusedRequestIsA400ThatNamesEveryFailedRule()
    {
        var (statusCode, response) = ResultHttpStatusMapper.Map(Refused().ToResult(NullLogger<ValidationRefusalAnswerTests>.Instance), new DefaultHttpContext());

        statusCode.ShouldBe(400);
        response.Title.ShouldBe("The request was invalid");
        response.Detail.ShouldNotBeNull().ShouldContain("Name: Name is required");
        response.Detail.ShouldContain("Port: Port must be greater than 0");
        response.Extensions["code"].ShouldBe("VALIDATION-20001");
    }

    // FDW-9069: the status and the code are the first refusal's, so the body also lists each refusal with its own code and text for a caller who must fix them all.
    // Two refusals are two messages written for the caller: a rule with a coded message of its own, and the one message that joins the rules that have none
    // (FDW-4738). Two rules without a code of their own are one refusal, whose reason names both.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ARequestRefusedForTwoReasonsListsBothWithTheirCodes()
    {
        var coded = ConfigurationValidatorLog<ValidationRefusalAnswerTests>.ConfigurationRejected(NullLogger<ValidationRefusalAnswerTests>.Instance, "ConnectionConfiguration", "Port: Port must be greater than 0");
        var refused = new ValidationResult(
        [
            new ValidationFailure("Name", "Name is required"),
            new ValidationFailure("Port", coded.Message) { ErrorCode = coded.Code, CustomState = coded },
        ]);

        var (_, response) = ResultHttpStatusMapper.Map(refused.ToResult(NullLogger<ValidationRefusalAnswerTests>.Instance), new DefaultHttpContext());

        response.Extensions.ShouldContainKey("refusals", "a refusal of two messages written for the caller lists both");
        var refusals = response.Extensions["refusals"].ShouldBeAssignableTo<IReadOnlyList<IReadOnlyDictionary<string, string>>>().ShouldNotBeNull();
        refusals.Select(refusal => refusal["code"]).ShouldBe(["VALIDATION-20003", "VALIDATION-20001"]);
        refusals.Select(refusal => refusal["message"]).ShouldBe(
        [
            "The 'ConnectionConfiguration' configuration failed validation: Port: Port must be greater than 0",
            "The input failed validation: Name: Name is required",
        ]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ARequestRefusedForOneReasonListsNoRefusals()
    {
        var one = new ValidationResult([new ValidationFailure("Name", "Name is required")]);

        var (_, response) = ResultHttpStatusMapper.Map(one.ToResult(NullLogger<ValidationRefusalAnswerTests>.Instance), new DefaultHttpContext());

        response.Extensions.ContainsKey("refusals").ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ARefusedRequestWithAValueIsA400TooNotA500()
    {
        var result = Refused().ToResult("value", NullLogger<ValidationRefusalAnswerTests>.Instance);

        var (statusCode, response) = ResultHttpStatusMapper.Map(result, new DefaultHttpContext());

        statusCode.ShouldBe(400);
        response.Extensions["code"].ShouldNotBe("UNKNOWN_ERROR");
    }
}
