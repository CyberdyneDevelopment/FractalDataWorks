using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Apps.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Apps.Validators;

/// <summary>States that a service row of an app is checked by <see cref="AppServiceConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "AppServiceConfiguration")]
public sealed class AppServiceConfigurationValidation : ValidatedConfiguration<AppServiceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppServiceConfigurationValidation"/> class.</summary>
    public AppServiceConfigurationValidation()
        : base("AppServiceConfiguration", new AppServiceConfigurationValidator())
    {
    }
}
