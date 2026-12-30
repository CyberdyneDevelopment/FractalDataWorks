using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;

namespace Fdw.Services.Settings;

/// <summary>Supplies the configured OrganizationSetting members, and the domain records they are listed by.</summary>
/// <remarks>The domain records tell a setting that has no value row from one whose value row is missing (FDW-8119).</remarks>
public interface IOrganizationSettingConfigurationProvider
    : IDomainConfigurationProvider<IOrganizationSettingImplementationConfiguration>,
      IDomainRecordProvider<DomainConfiguration>,
      IConfigurationImplementationRows
{
}
