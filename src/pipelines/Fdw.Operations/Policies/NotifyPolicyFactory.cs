using Fdw.Operations.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds Notify policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class NotifyPolicyFactory : PolicyFactoryBase<NotifyPolicy, NotifyPolicyConfiguration>
{
    private readonly IEvaluationNotifier? _notifier;

    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="notifier">What the policy acts through, when the host registered it.</param>
    public NotifyPolicyFactory(ILogger<NotifyPolicyFactory> logger, IEvaluationNotifier? notifier = null)
        : base(logger)
    {
        _notifier = notifier;
    }

    /// <inheritdoc/>
    protected override NotifyPolicy Build(NotifyPolicyConfiguration configuration) => new(configuration, _notifier, Logger);
}
