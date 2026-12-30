using Fdw.Collections;

namespace Fdw.Operations.Execution;

/// <summary>A server setting that widens what a caller reaches (FDW-8429, FDW-8194). Its name is the setting's name.</summary>
public interface IExecutionReachSetting : ITypeOption<int, ExecutionReachSettingBase>
{
    /// <summary>Gets a value indicating whether turning the setting on needs the host to read memberships.</summary>
    bool NeedsMemberships { get; }
}
