using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>Reads and writes the apps that are available (FDW-9993).</summary>
public interface IAppConfigurationProvider
    : IDomainConfigurationProvider<IAppImplementationConfiguration>,
      IDomainRecordProvider<AppDomainConfiguration>,
      IDomainMemberPageProvider<IAppImplementationConfiguration>
{
}
