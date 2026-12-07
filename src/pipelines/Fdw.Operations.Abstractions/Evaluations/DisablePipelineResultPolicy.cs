using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Disables the pipeline until a person enables it again; a run in flight finishes.</summary>
[TypeOption(typeof(ResultPolicies), "DisablePipeline")]
public sealed class DisablePipelineResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="DisablePipelineResultPolicy"/> class.</summary>
    public DisablePipelineResultPolicy() : base("DisablePipeline", "Disables the pipeline until a person enables it again; a run in flight finishes.", needsPolicy: false, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (EscalationServices.Find<IPipelineDisabler>(services) is not { } disabler)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(IPipelineDisabler), logger);
        }

        return await disabler.Disable(firing, cancellationToken).ConfigureAwait(false);
    }
}
