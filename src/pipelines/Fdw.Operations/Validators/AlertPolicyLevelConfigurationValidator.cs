using System;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using Fdw.Messages;
using Fdw.Validation;
using Fdw.Operations.Abstractions.TypeCollections.Escalation;
using Fdw.Operations.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Validators;

/// <summary>
/// Validator for <see cref="AlertPolicyLevelConfiguration"/>. A level's severity is one of <see cref="EscalationSeverities"/>, the list the API serves to the console (FDW-4693).
/// </summary>
public sealed class AlertPolicyLevelConfigurationValidator : FdwConfigurationValidator<AlertPolicyLevelConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AlertPolicyLevelConfigurationValidator"/> class.
    /// </summary>
    public AlertPolicyLevelConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        RuleFor(x => x.Level)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Level must be at least 1");

        RuleFor(x => x.DelayMinutes)
            .GreaterThanOrEqualTo(0)
            .WithMessage("DelayMinutes must be 0 or greater");

        RuleFor(x => x.NotificationChannel)
            .NotEmpty()
            .WithMessage("NotificationChannel is required");

        // Why a custom rule: each reason is its own coded message, so the failure carries that message's code and text, and the message itself in its custom state for the validator runner to pass on (one reason, one message).
        RuleFor(x => x.Severity)
            .Custom((severity, context) =>
            {
                if (string.IsNullOrWhiteSpace(severity))
                {
                    Refuse(context, EscalationValidationLog<AlertPolicyLevelConfigurationValidator>.SeverityNotStated(NullLogger<AlertPolicyLevelConfigurationValidator>.Instance));
                }
                else if (ReferenceEquals(EscalationSeverities.ByName(severity), EscalationSeverities.NotFound))
                {
                    Refuse(context, EscalationValidationLog<AlertPolicyLevelConfigurationValidator>.SeverityUnknown(NullLogger<AlertPolicyLevelConfigurationValidator>.Instance, severity, string.Join(", ", EscalationSeverities.All().Select(option => option.Name).OrderBy(name => name, StringComparer.Ordinal))));
                }
            });
    }

    private static void Refuse(ValidationContext<AlertPolicyLevelConfiguration> context, IGenericMessage message) =>
        context.AddFailure(new ValidationFailure(nameof(AlertPolicyLevelConfiguration.Severity), message.Message) { ErrorCode = message.Code, CustomState = message });
}
