using Fdw.Collections.Attributes;
using Fdw.Services.Settings;

namespace Fdw.Operations.Execution;

/// <summary>A caller acting in the global tenant also reaches the system tenant's rows.</summary>
[TypeOption(typeof(ExecutionReachSettings), SettingDefinitions.GlobalCallerReachesSystemTenant)]
public sealed class GlobalCallerReachesSystemTenantSetting : ExecutionReachSettingBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalCallerReachesSystemTenantSetting"/> class.</summary>
    public GlobalCallerReachesSystemTenantSetting()
        : base(SettingDefinitions.GlobalCallerReachesSystemTenant)
    {
    }
}
