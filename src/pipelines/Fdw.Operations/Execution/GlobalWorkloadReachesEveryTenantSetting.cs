using Fdw.Collections.Attributes;
using Fdw.Services.Settings;

namespace Fdw.Operations.Execution;

/// <summary>A caller acting in the global tenant without the global tenant claim, whose principal is a member of the global tenant, reaches every tenant's execution items, for reads and changes.</summary>
[TypeOption(typeof(ExecutionReachSettings), SettingDefinitions.GlobalWorkloadReachesEveryTenant)]
public sealed class GlobalWorkloadReachesEveryTenantSetting : ExecutionReachSettingBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalWorkloadReachesEveryTenantSetting"/> class.</summary>
    public GlobalWorkloadReachesEveryTenantSetting()
        : base(SettingDefinitions.GlobalWorkloadReachesEveryTenant, needsMemberships: true)
    {
    }
}
