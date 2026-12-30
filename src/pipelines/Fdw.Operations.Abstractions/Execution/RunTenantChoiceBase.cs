using System;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>The base of the values of the setting <c>ManualTriggerRecordsTenantOf</c>.</summary>
public abstract class RunTenantChoiceBase : TypeOptionBase<RunTenantChoiceBase>, IRunTenantChoice
{
    /// <summary>Initializes a new instance of the <see cref="RunTenantChoiceBase"/> class.</summary>
    /// <param name="name">The value, as the setting states it.</param>
    /// <param name="needsPipelinesTenant">Whether this choice needs the pipeline's tenant.</param>
    protected RunTenantChoiceBase(string name, bool needsPipelinesTenant = false)
        : base(name)
    {
        NeedsPipelinesTenant = needsPipelinesTenant;
    }

    /// <inheritdoc />
    public bool NeedsPipelinesTenant { get; }

    /// <inheritdoc />
    public abstract Guid? TenantOf(Guid? callersTenant, Guid? pipelinesTenant);
}
