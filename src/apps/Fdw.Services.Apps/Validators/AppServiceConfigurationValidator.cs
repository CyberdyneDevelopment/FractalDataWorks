using Fdw.Services.Apps.Configuration;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.Apps.Validators;

/// <summary>A service row of an app states the service and its place in the app.</summary>
public sealed class AppServiceConfigurationValidator : FdwConfigurationValidator<AppServiceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppServiceConfigurationValidator"/> class.</summary>
    public AppServiceConfigurationValidator()
    {
        RuleFor(x => x.ServiceName).NotEmpty().WithMessage("ServiceName is required");
        RuleFor(x => x.Ordinal).GreaterThanOrEqualTo(0).WithMessage("A service states where it comes in the app, from 0");
    }
}
