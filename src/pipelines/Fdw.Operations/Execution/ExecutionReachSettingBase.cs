using Fdw.Collections;

namespace Fdw.Operations.Execution;

/// <summary>The base of the server settings that widen what a caller reaches.</summary>
public abstract class ExecutionReachSettingBase : TypeOptionBase<ExecutionReachSettingBase>, IExecutionReachSetting
{
    /// <summary>Initializes a new instance of the <see cref="ExecutionReachSettingBase"/> class.</summary>
    /// <param name="name">The setting's name.</param>
    /// <param name="needsMemberships">Whether turning it on needs the host to read memberships.</param>
    protected ExecutionReachSettingBase(string name, bool needsMemberships = false)
        : base(name)
    {
        NeedsMemberships = needsMemberships;
    }

    /// <inheritdoc />
    public bool NeedsMemberships { get; }
}
