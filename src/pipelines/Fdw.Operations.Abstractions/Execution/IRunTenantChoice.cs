using System;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>One value of the server setting <c>ManualTriggerRecordsTenantOf</c>: which tenant a person's manual trigger of a pipeline records its run in (FDW-8428).</summary>
public interface IRunTenantChoice : ITypeOption<int, RunTenantChoiceBase>
{
    /// <summary>Gets a value indicating whether this choice needs the pipeline's tenant, so a trigger reads it only for a choice that does.</summary>
    bool NeedsPipelinesTenant { get; }

    /// <summary>Gives the tenant the trigger states for the run.</summary>
    /// <param name="callersTenant">The tenant the caller acts in, or null when its token states none.</param>
    /// <param name="pipelinesTenant">The tenant the pipeline belongs to, or null when it was not read.</param>
    /// <returns>The tenant, or null when this choice's own tenant was not given; never the other choice's, so the tracker refuses a run with none.</returns>
    Guid? TenantOf(Guid? callersTenant, Guid? pipelinesTenant);
}
