using Fdw.Services.DataTests.Configuration;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.DataTests.Validators;

/// <summary>A tag states its text.</summary>
public sealed class DataTestSuiteTagConfigurationValidator : FdwConfigurationValidator<DataTestSuiteTagConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteTagConfigurationValidator"/> class.</summary>
    public DataTestSuiteTagConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("A tag cannot be empty");
    }
}
