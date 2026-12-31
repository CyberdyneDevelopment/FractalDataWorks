using System;
using Fdw.Operations.Policies;
using Fdw.Operations.Validators;
using Fdw.Results;
using Fdw.Validation.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.Steps;

/// <summary>The steps of AlertPolicyRefusalAnswers.feature (FDW-4738, FDW-9493): a level or recipient through the configuration validators, and its refusal through the HTTP status mapper.</summary>
[Binding]
internal sealed class AlertPolicyRefusalAnswerSteps
{
    private Func<Result>? _check;
    private (int Status, ProblemDetails Response)? _answer;

    public AlertPolicyRefusalAnswerSteps()
    {
        ConfigurationValidators.RegisterMember(new AlertPolicyLevelConfigurationValidation());
        ConfigurationValidators.RegisterMember(new AlertPolicyLevelRecipientConfigurationValidation());
    }

    [Given("a level {string} of the severity {string}")]
    public void ALevel(string name, string severity) =>
        _check = () => ConfigurationValidatorRunner.Validate(
            new AlertPolicyLevelConfiguration { Id = Guid.NewGuid(), Name = name, Level = 1, DelayMinutes = 0, NotificationChannel = "Email", Severity = severity },
            NullLogger<AlertPolicyRefusalAnswerSteps>.Instance);

    [Given("a recipient of the type {string}")]
    public void ARecipient(string type) =>
        _check = () => ConfigurationValidatorRunner.Validate(
            new AlertPolicyLevelRecipientConfiguration { Id = Guid.NewGuid(), Name = "oncall", Recipient = "oncall@example.com", RecipientType = type }, NullLogger<AlertPolicyRefusalAnswerSteps>.Instance);

    [When("it is checked and answered")]
    public void ItIsCheckedAndAnswered() =>
        _answer = ResultHttpStatusMapper.Map(Assert.IsAssignableFrom<Func<Result>>(_check)(), new DefaultHttpContext());

    [Then("the answer is {int} with the code {string}, saying {string}")]
    public void TheAnswerIs(int status, string code, string words)
    {
        var (answered, response) = Assert.IsType<(int, ProblemDetails)>(_answer);
        Assert.Equal((status, code), (answered, response.Extensions["code"]?.ToString()));
        Assert.Contains(words, response.Detail ?? string.Empty, StringComparison.Ordinal);
    }
}
