using Fdw.Services.DataTests.Configuration;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.DataTests.Validators;

/// <summary>What a data test suite states before it is written; nothing here is assumed for it.</summary>
public sealed class DataTestSuiteConfigurationValidator : FdwConfigurationValidator<DataTestSuiteImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteConfigurationValidator"/> class.</summary>
    public DataTestSuiteConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required");
        RuleFor(x => x.Owner).NotEmpty().WithMessage("Owner is required");
        RuleFor(x => x.FeatureText).NotEmpty().WithMessage("FeatureText is required");
        RuleFor(x => x.Language).NotEmpty().WithMessage("Language is required");
        RuleForEach(x => x.Tags).Must(tag => !string.IsNullOrWhiteSpace(tag.Name)).WithMessage("A tag cannot be empty");
    }
}
