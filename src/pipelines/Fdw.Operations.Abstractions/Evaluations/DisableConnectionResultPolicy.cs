using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Disables the connection until a person enables it again.</summary>
[TypeOption(typeof(ResultPolicies), "DisableConnection")]
public sealed class DisableConnectionResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="DisableConnectionResultPolicy"/> class.</summary>
    public DisableConnectionResultPolicy() : base("DisableConnection", "Disables the connection until a person enables it again.", needsPolicy: false, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (EscalationServices.Find<IConnectionDisabler>(services) is not { } disabler)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(IConnectionDisabler), logger);
        }

        return await disabler.Disable(firing, cancellationToken).ConfigureAwait(false);
    }
}
