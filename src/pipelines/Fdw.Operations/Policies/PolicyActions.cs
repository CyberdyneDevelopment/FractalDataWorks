using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>
/// The policies (FDW-9493): reads a policy by its Id, refuses a policy whose type cannot act on the subject that fired, builds it through its type's factory and has it act.
/// </summary>
internal sealed class PolicyActions : IPolicies
{
    private readonly IPolicyConfigurationProvider _configurations;
    private readonly IPolicyServiceProvider _services;
    private readonly IPolicyHolds _holds;
    private readonly ILogger _logger;

    public PolicyActions(IPolicyConfigurationProvider configurations, IPolicyServiceProvider services, IPolicyHolds holds, ILogger? logger = null)
    {
        _configurations = configurations;
        _services = services;
        _holds = holds;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        PolicyLog.PolicyReading(_logger, policyId, firing.EvaluationName);
        var read = await Get(policyId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } policy)
        {
            return read;
        }

        if (!policy.Type.CanActOn(firing.Subject.Kind))
        {
            return GenericResult.Failure(
                OperationsResultCodes.ByName("PolicyCannotActOnSubject"),
                _logger,
                ResultDetails.Create().With("Policy", policy.Name).With("PolicyType", policy.Type.Name).With("Judges", firing.Subject.Kind.Name).With("Evaluation", firing.EvaluationName)
                    .With("ActsOn", string.Join(", ", policy.Type.ActsOn.Select(subject => subject.Name))));
        }

        var built = await _services.Get(policyId, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure || built.Value is not { } acting)
        {
            return built;
        }

        var acted = await acting.Act(firing, cancellationToken).ConfigureAwait(false);
        if (acted.IsSuccess)
        {
            PolicyLog.PolicyActed(_logger, policy.Type.Name, policy.Name, policy.Id, firing.EvaluationName, firing.RuleNumber, firing.Subject.Kind.Name, firing.Subject.Name);
        }

        return acted;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default)
    {
        var read = await _configurations.Get(policyId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.ToNewResult<Policy>();
        }

        if (read.Value is not { } configuration)
        {
            return GenericResult<Policy>.Failure(OperationsResultCodes.ByName("PolicyNotFound"), _logger, ResultDetails.Create().With("PolicyId", policyId));
        }

        var type = PolicyTypes.ByName(configuration.Implementation);
        return ReferenceEquals(type, PolicyTypes.NotFound)
            ? GenericResult<Policy>.Failure(
                OperationsResultCodes.ByName("PolicyTypeNotRegistered"), _logger, ResultDetails.Create().With("Policy", configuration.Name).With("PolicyType", configuration.Implementation))
            : GenericResult<Policy>.Success(new Policy(configuration.Id, configuration.Name, type, configuration));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default)
    {
        for (var index = 0; index < rulePolicies.Count; index++)
        {
            var read = await Get(rulePolicies[index], cancellationToken).ConfigureAwait(false);
            if (read.IsFailure || read.Value is not { } policy)
            {
                return read;
            }

            if (!policy.Type.ActsOn.Any(type.JudgesSubject))
            {
                return GenericResult.Failure(
                    OperationsResultCodes.ByName("PolicyCannotActOnSubject"),
                    _logger,
                    ResultDetails.Create().With("Policy", policy.Name).With("PolicyType", policy.Type.Name)
                        .With("Judges", string.Join(", ", type.Judges.Select(subject => subject.Name)))
                        .With("ActsOn", string.Join(", ", policy.Type.ActsOn.Select(subject => subject.Name)))
                        .With("Evaluation", evaluationName).With("Rule", index + 1));
            }
        }

        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public Task<IGenericResult<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default)
        => _holds.Active(tenantId, subjectKind.Name, subjectId, at, cancellationToken);
}
