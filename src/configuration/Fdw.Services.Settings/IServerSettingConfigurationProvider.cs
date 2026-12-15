using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;

namespace Fdw.Services.Settings;

/// <summary>Supplies the configured ServerSetting members, and the domain records they are listed by.</summary>
/// <remarks>The domain records tell a setting that has no row from one whose member row is missing (FDW-8053).</remarks>
public interface IServerSettingConfigurationProvider
    : IDomainConfigurationProvider<IServerSettingImplementationConfiguration>,
      IDomainRecordProvider<DomainConfiguration>,
      IDomainMemberPageProvider<IServerSettingImplementationConfiguration>
{
}
