using Fdw.Collections.Attributes;
using Fdw.Services.Settings;

namespace Fdw.Operations.Execution;

/// <summary>A tenant run of the global tenant also reads the system tenant's execution items.</summary>
[TypeOption(typeof(ExecutionReachSettings), SettingDefinitions.GlobalRunReachesSystemTenant)]
public sealed class GlobalRunReachesSystemTenantSetting : ExecutionReachSettingBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalRunReachesSystemTenantSetting"/> class.</summary>
    public GlobalRunReachesSystemTenantSetting()
        : base(SettingDefinitions.GlobalRunReachesSystemTenant)
    {
    }
}
