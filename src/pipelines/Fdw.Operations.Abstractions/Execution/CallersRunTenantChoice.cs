using System;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>The run is recorded in the tenant the person acts in (shipped).</summary>
[TypeOption(typeof(RunTenantChoices), "Caller")]
public sealed class CallersRunTenantChoice : RunTenantChoiceBase
{
    /// <summary>Initializes a new instance of the <see cref="CallersRunTenantChoice"/> class.</summary>
    public CallersRunTenantChoice()
        : base("Caller")
    {
    }

    /// <inheritdoc />
    public override Guid? TenantOf(Guid? callersTenant, Guid? pipelinesTenant) => callersTenant;
}
