using System;
using System.Linq;
using Fdw.Operations.Abstractions.TypeCollections.Escalation;
using Fdw.Operations.Policies;
using Fdw.Operations.Validators;
using FluentValidation.Results;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of AlertPolicyChoices.feature (FDW-4693, FDW-9493): the level and recipient validators of an Alert policy, over the severity or type a scenario states.</summary>
[Binding]
internal sealed class AlertPolicyChoiceSteps
{
    private ValidationResult? _checked;

    private ValidationResult Checked() => Assert.IsType<ValidationResult>(_checked);

    [Then("the severities are {string}")]
    public static void TheSeveritiesAre(string names) =>
        Assert.Equal(names.Split(", "), EscalationSeverities.All().Select(option => option.Name).Order(StringComparer.Ordinal));

    [Then("the recipient types are {string}")]
    public static void TheRecipientTypesAre(string names) =>
        Assert.Equal(names.Split(", "), EscalationRecipientTypes.All().Select(option => option.Name).Order(StringComparer.Ordinal));

    [When("a level of the severity {string} is checked")]
    public void ALevelIsChecked(string severity) =>
        _checked = new AlertPolicyLevelConfigurationValidator().Validate(
            new AlertPolicyLevelConfiguration { Id = Guid.NewGuid(), Name = "Level1", Level = 1, DelayMinutes = 0, NotificationChannel = "Email", Severity = severity });

    [When("a level whose severity is {int} spaces is checked")]
    public void ALevelOfSpacesIsChecked(int spaces) => ALevelIsChecked(new string(' ', spaces));

    [When("a recipient of the type {string} is checked")]
    public void ARecipientIsChecked(string type) =>
        _checked = new AlertPolicyLevelRecipientConfigurationValidator().Validate(
            new AlertPolicyLevelRecipientConfiguration { Id = Guid.NewGuid(), Name = "oncall", Recipient = "oncall@example.com", RecipientType = type });

    [When("a recipient whose type is {int} spaces is checked")]
    public void ARecipientOfSpacesIsChecked(int spaces) => ARecipientIsChecked(new string(' ', spaces));

    [Then("the level passes")]
    [Then("the recipient passes")]
    public void ItPasses() => Assert.True(Checked().IsValid, string.Join("; ", Checked().Errors.Select(error => error.ErrorMessage)));

    [Then("the one refusal is of {string} with the code {string}, saying {string}")]
    public void TheOneRefusal(string property, string code, string words)
    {
        var refusal = Assert.Single(Checked().Errors);
        Assert.Equal((property, code), (refusal.PropertyName, refusal.ErrorCode));
        Assert.Contains(words, refusal.ErrorMessage, StringComparison.Ordinal);
    }
}
