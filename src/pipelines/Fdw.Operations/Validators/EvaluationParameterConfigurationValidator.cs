using System;
using System.Linq;
using FluentValidation;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Validation;

namespace Fdw.Operations.Validators;

/// <summary>
/// Validator for <see cref="EvaluationParameterConfiguration"/> (FDW-4046): a parameter names itself, a data type that can be read, and a value that reads as that type.
/// </summary>
public sealed class EvaluationParameterConfigurationValidator : FdwConfigurationValidator<EvaluationParameterConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationParameterConfigurationValidator"/> class.
    /// </summary>
    public EvaluationParameterConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required")
            .MaximumLength(100)
            .WithMessage("Name must not exceed 100 characters");

        RuleFor(x => x.DataType)
            .NotEmpty()
            .WithMessage("DataType is required")
            .Must(dataType => string.IsNullOrEmpty(dataType) || EvaluationValueText.DataTypes.Contains(dataType, StringComparer.Ordinal))
            .WithMessage(x => $"DataType '{x.DataType}' is not one of {string.Join(", ", EvaluationValueText.DataTypes)}");

        RuleFor(x => x)
            .Must(parameter => parameter.Value is { } text && EvaluationValueText.Read(parameter.DataType, text) is not null)
            .When(x => EvaluationValueText.DataTypes.Contains(x.DataType, StringComparer.Ordinal))
            .WithName("Value")
            .WithMessage(x => $"The value of '{x.Name}' is missing or is not a {x.DataType}");
    }
}
