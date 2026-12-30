using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Execution;

/// <summary>
/// The server settings that widen what a caller reaches among rows that carry a tenant (FDW-8429, FDW-8194). Each is shipped off: the value is
/// declared on the operations service option, a host changes it with <c>ServiceTypeDefaults.Override</c> before Register, and a server setting
/// row wins.
/// </summary>
[TypeCollection(typeof(ExecutionReachSettingBase), typeof(IExecutionReachSetting), typeof(ExecutionReachSettings))]
[ExcludeFromCodeCoverage]
public abstract partial class ExecutionReachSettings : TypeCollectionBase<ExecutionReachSettingBase, IExecutionReachSetting> { }
