using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Apps.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Apps.Validators;

/// <summary>States that an app is checked by <see cref="AppConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "AppImplementationConfiguration")]
public sealed class AppConfigurationValidation : ValidatedConfiguration<AppImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppConfigurationValidation"/> class.</summary>
    public AppConfigurationValidation()
        : base("AppImplementationConfiguration", new AppConfigurationValidator())
    {
    }
}
