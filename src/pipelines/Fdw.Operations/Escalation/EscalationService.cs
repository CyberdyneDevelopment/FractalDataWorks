using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Logging;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Escalation;

/// <summary>
/// Reads the Alert policies (FDW-9493; the escalation policies before 1.9) from the policy domain: <see cref="IPolicyConfigurationProvider"/>, whose base Get composes the
/// Policy→AlertPolicyConfiguration→Levels→Recipients aggregate. A policy is written through the policy routes (<c>/policies</c>), which check it with its type, so this service
/// writes nothing.
/// </summary>
public sealed class EscalationService : IEscalationService
{
    private readonly IPolicyConfigurationProvider _provider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EscalationService"/> class.
    /// </summary>
    /// <param name="provider">The policy domain's configuration provider.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public EscalationService(IPolicyConfigurationProvider provider, ILoggerFactory loggerFactory)
    {
        _provider = provider;
        _logger = loggerFactory?.CreateLogger<EscalationService>()
            ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IEscalationPolicy>> GetPolicy(
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        OperationsLog.EscalationFetchingPolicy(_logger, policyId);

        var result = await _provider.Get(policyId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            return result.ToNewResult<IEscalationPolicy>();

        // A policy of another type is not an escalation policy: answered as one that does not exist.
        return result.Value is IAlertPolicyConfiguration alert
            ? GenericResult<IEscalationPolicy>.Success(new EscalationPolicyRecord(alert))
            : GenericResult<IEscalationPolicy>.Failure(OperationsLog.EscalationPolicyNotFound(_logger, policyId));
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetAllPolicies(
        CancellationToken cancellationToken = default)
        => ReadPolicies(enabledOnly: false, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetEnabledPolicies(
        CancellationToken cancellationToken = default)
        => ReadPolicies(enabledOnly: true, cancellationToken);

    // The two reads differ only in which headers they read in full: the list wants every policy and its state, the alert engine only the enabled ones (FDW-4874).
    private async Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> ReadPolicies(bool enabledOnly, CancellationToken cancellationToken)
    {
        OperationsLog.EscalationListingPolicies(_logger);

        var headers = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!headers.IsSuccess)
            return headers.ToNewResult<IReadOnlyList<IEscalationPolicy>>();

        var policies = new List<IEscalationPolicy>();
        foreach (var header in (headers.Value ?? []).OfType<IAlertPolicyConfiguration>().Where(c => !enabledOnly || c.IsEnabled))
        {
            var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!full.IsSuccess)
                return full.ToNewResult<IReadOnlyList<IEscalationPolicy>>();
            if (full.Value is IAlertPolicyConfiguration alert)
                policies.Add(new EscalationPolicyRecord(alert));
        }

        OperationsLog.EscalationPoliciesFound(_logger, policies.Count);
        return GenericResult<IReadOnlyList<IEscalationPolicy>>.Success(policies);
    }

    /// <inheritdoc />
    public Task<IGenericResult<IEscalationPolicy?>> GetPolicyForWorkflow(
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => GetPolicyMatching(c => c.WorkflowId == workflowId, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<IEscalationPolicy?>> GetPolicyForSchedule(
        Guid scheduleId,
        CancellationToken cancellationToken = default)
        => GetPolicyMatching(c => c.ScheduleId == scheduleId, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<Guid>> TenantOf(Guid policyId, CancellationToken cancellationToken = default) => _provider.TenantOf(policyId, cancellationToken);

    private async Task<IGenericResult<IEscalationPolicy?>> GetPolicyMatching(
        Func<IAlertPolicyConfiguration, bool> predicate,
        CancellationToken cancellationToken)
    {
        var headers = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!headers.IsSuccess)
            return headers.ToNewResult<IEscalationPolicy?>();

        var header = (headers.Value ?? []).OfType<IAlertPolicyConfiguration>().FirstOrDefault(c => c.IsEnabled && predicate(c));
        if (header is null)
            return GenericResult<IEscalationPolicy?>.Success(null);

        var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!full.IsSuccess)
            return full.ToNewResult<IEscalationPolicy?>();

        return GenericResult<IEscalationPolicy?>.Success(full.Value is IAlertPolicyConfiguration alert ? new EscalationPolicyRecord(alert) : null);
    }
}
