using System;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>The run is recorded in the tenant the pipeline belongs to.</summary>
[TypeOption(typeof(RunTenantChoices), "Pipeline")]
public sealed class PipelinesRunTenantChoice : RunTenantChoiceBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelinesRunTenantChoice"/> class.</summary>
    public PipelinesRunTenantChoice()
        : base("Pipeline", needsPipelinesTenant: true)
    {
    }

    /// <inheritdoc />
    public override Guid? TenantOf(Guid? callersTenant, Guid? pipelinesTenant) => pipelinesTenant;
}
