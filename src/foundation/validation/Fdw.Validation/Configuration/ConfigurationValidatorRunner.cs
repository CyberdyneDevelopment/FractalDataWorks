using System;
using FluentValidation;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Validation.Configuration;

/// <summary>
/// Checks a configuration with the validator its class declares, before the configuration is written (FDW-3541).
/// </summary>
/// <remarks>
/// A class that states <see cref="IConfigurationValidator.NoValidationReason"/> passes. A class with no declaration is refused by
/// <see cref="ConfigurationValidatorResolver"/>, and a configuration its validator refuses is one failure with a message for each rule that has a
/// coded message of its own (it keeps its code and client text) and one message naming the other rules, so a host answers it with 400 (FDW-4738).
/// </remarks>
public static class ConfigurationValidatorRunner
{
    /// <summary>Checks a configuration.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="configuration">The configuration about to be written.</param>
    /// <param name="logger">The logger a refusal is logged to.</param>
    /// <returns>Success, or a coded failure when no option speaks for the class or its validator refuses the configuration.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60001, 60002)]
    [ReturnsResultCodes(90002, 91010)]
    public static Result Validate<TOwner>(object configuration, ILogger<TOwner> logger)
    {
        var found = ConfigurationValidatorResolver.Find(configuration.GetType(), logger);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();

        if (foundValue!.Validator is not { } validator)
            return Result.Succeeded();

        var validated = validator.Validate(new ValidationContext<object>(configuration));
        return validated.IsValid
            ? Result.Succeeded()
            : Failure.From(ValidationFailureMessages.From(
                validated,
                details => ConfigurationValidatorLog<TOwner>.ConfigurationRejected(logger, configuration.GetType().Name, details)));
    }
}
