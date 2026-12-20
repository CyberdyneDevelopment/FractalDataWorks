using System.Runtime.CompilerServices;
using Fdw.Services.Settings.Validation;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// Registers the validator options this test assembly reaches across assemblies, as a host's generated registration does: a test assembly runs no host,
/// so without it the runner finds no validator for a server setting row and answers VALIDATION-60001 (FDW-8428).
/// </summary>
internal static class TestTypeOptionRegistration
{
    [ModuleInitializer]
    internal static void Register()
    {
        ConfigurationValidators.RegisterMember(new ServerSettingConfigurationValidation());
        ConfigurationValidators.RegisterMember(new TenantSettingConfigurationValidation());
    }
}
