using Fdw.Services.DataTests.Configuration;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.DataTests.Validators;

/// <summary>A case states the name of its scenario and its place in the text.</summary>
public sealed class DataTestCaseConfigurationValidator : FdwConfigurationValidator<DataTestCaseConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestCaseConfigurationValidator"/> class.</summary>
    public DataTestCaseConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("A case states the name of its scenario");
        RuleFor(x => x.Ordinal).GreaterThanOrEqualTo(0).WithMessage("A case states where it comes in the text, from 0");
    }
}
