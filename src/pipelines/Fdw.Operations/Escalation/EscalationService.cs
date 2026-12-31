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
    private readonly ILogger<EscalationService> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IEscalationPolicy>> GetPolicy(
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        OperationsLog<EscalationService>.EscalationFetchingPolicy(_logger, policyId);

        var result = await _provider.Get(policyId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            return result.PassUp<IEscalationPolicy>();

        // A policy of another type is not an escalation policy: answered as one that does not exist.
        return result.HasSucceeded(out var resultValue) && resultValue is IAlertPolicyConfiguration alert
            ? Result<IEscalationPolicy>.Succeeded(new EscalationPolicyRecord(alert))
            : Failure.From(OperationsLog<EscalationService>.EscalationPolicyNotFound(_logger, policyId));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IEscalationPolicy>>> GetAllPolicies(
        CancellationToken cancellationToken = default)
        => ReadPolicies(enabledOnly: false, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IEscalationPolicy>>> GetEnabledPolicies(
        CancellationToken cancellationToken = default)
        => ReadPolicies(enabledOnly: true, cancellationToken);

    // The two reads differ only in which headers they read in full: the list wants every policy and its state, the alert engine only the enabled ones (FDW-4874).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IEscalationPolicy>>> ReadPolicies(bool enabledOnly, CancellationToken cancellationToken)
    {
        OperationsLog<EscalationService>.EscalationListingPolicies(_logger);

        var headers = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        // No policy rows is an empty list (FDW-8934), so it reads as no policies; a failed or cancelled read passes up.
        if (!headers.HasSucceeded(out var headersValue) || headersValue is null)
            return headers.PassUp<IReadOnlyList<IEscalationPolicy>>();

        var policies = new List<IEscalationPolicy>();
        foreach (var header in headersValue.OfType<IAlertPolicyConfiguration>().Where(c => !enabledOnly || c.IsEnabled))
        {
            var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!full.IsSuccess)
                return full.PassUp<IReadOnlyList<IEscalationPolicy>>();
            if (full.HasSucceeded(out var fullValue) && fullValue is IAlertPolicyConfiguration alert)
                policies.Add(new EscalationPolicyRecord(alert));
        }

        OperationsLog<EscalationService>.EscalationPoliciesFound(_logger, policies.Count);
        return Result<IReadOnlyList<IEscalationPolicy>>.Succeeded(policies);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IEscalationPolicy?>> GetPolicyForWorkflow(
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => GetPolicyMatching(c => c.WorkflowId == workflowId, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IEscalationPolicy?>> GetPolicyForSchedule(
        Guid scheduleId,
        CancellationToken cancellationToken = default)
        => GetPolicyMatching(c => c.ScheduleId == scheduleId, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<Guid>> TenantOf(Guid policyId, CancellationToken cancellationToken = default) => _provider.TenantOf(policyId, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEscalationPolicy?>> GetPolicyMatching(
        Func<IAlertPolicyConfiguration, bool> predicate,
        CancellationToken cancellationToken)
    {
        var headers = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!headers.HasSucceeded(out var headersValue) || headersValue is null)
            return headers.PassUp<IEscalationPolicy?>();

        var header = headersValue.OfType<IAlertPolicyConfiguration>().FirstOrDefault(c => c.IsEnabled && predicate(c));
        if (header is null)
            return Result<IEscalationPolicy?>.NoValue();

        var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!full.IsSuccess)
            return full.PassUp<IEscalationPolicy?>();

        return full.HasSucceeded(out var fullValue) && fullValue is IAlertPolicyConfiguration alert
            ? Result<IEscalationPolicy?>.Succeeded(new EscalationPolicyRecord(alert))
            : Result<IEscalationPolicy?>.NoValue();
    }
}
