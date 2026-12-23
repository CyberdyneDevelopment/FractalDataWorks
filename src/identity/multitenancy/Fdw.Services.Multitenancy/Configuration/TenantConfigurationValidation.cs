using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>States that every tenant implementation is checked by <see cref="TenantConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "ITenantImplementationConfiguration")]
public sealed class TenantConfigurationValidation : ValidatedConfiguration<ITenantImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="TenantConfigurationValidation"/> class.</summary>
    public TenantConfigurationValidation()
        : base("ITenantImplementationConfiguration", new TenantConfigurationValidator())
    {
    }
}
