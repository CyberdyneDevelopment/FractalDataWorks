using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Services.Outbound;
using Fdw.Operations.Configuration;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Conventions;

namespace Fdw.Operations.Escalation;

/// <summary>
/// CRUD service for managing escalation policies. Delegates all data access to
/// <see cref="EscalationConfigurationProvider"/> — the keystone provider whose base Get composes the
/// Policy→Levels→Recipients aggregate (physical-key cascade) and whose base Save cascades children
/// (version-on-write, physical FK resolution). This service holds only escalation business shaping;
/// it no longer issues raw DataGateway commands or hand-rolls hierarchy loading.
/// </summary>
public sealed class EscalationService : IEscalationService
{
    /// <summary>The id of a policy no one has saved yet: the provider mints its own on the first save.</summary>
    [PlatformDefault]
    private static readonly Guid NotYetMinted = Guid.Empty;

    private const string EscalationPolicyDomain = "EscalationPolicy";

    private readonly IEscalationConfigurationProvider _provider;
    private readonly IOutboundAddressPolicy _outboundAddresses;
    private readonly IRecipientDomainPolicy _recipientDomains;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EscalationService"/> class.
    /// </summary>
    /// <param name="provider">The escalation configuration provider (composes the aggregate on read, cascades on save).</param>
    /// <param name="outboundAddresses">The platform administrator's list of the addresses the host may call (FDW-9245).</param>
    /// <param name="recipientDomains">The platform administrator's list of the recipient domains the host may send to (FDW-9245).</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public EscalationService(
        IEscalationConfigurationProvider provider,
        IOutboundAddressPolicy outboundAddresses,
        IRecipientDomainPolicy recipientDomains,
        ILoggerFactory loggerFactory)
    {
        _provider = provider;
        _outboundAddresses = outboundAddresses;
        _recipientDomains = recipientDomains;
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
        if (result.Value is null)
            return GenericResult<IEscalationPolicy>.Failure(
                OperationsLog.EscalationPolicyNotFound(_logger, policyId));

        return GenericResult<IEscalationPolicy>.Success(new EscalationPolicyRecord(result.Value));
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetAllPolicies(
        CancellationToken cancellationToken = default)
        => ReadPolicies(enabledOnly: false, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The filter is a condition of the one query that reads the policies, each composed whole; no description is read (FDW-8147).</remarks>
    public async Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetPolicies(IFilterExpression? filter, CancellationToken cancellationToken = default)
    {
        OperationsLog.EscalationListingPolicies(_logger);

        var read = await _provider.ReadEvery(filter, null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } found)
            return read.ToNewResult<IReadOnlyList<IEscalationPolicy>>();

        List<IEscalationPolicy> policies = [.. found.Select(policy => new EscalationPolicyRecord(policy))];
        OperationsLog.EscalationPoliciesFound(_logger, policies.Count);
        return GenericResult<IReadOnlyList<IEscalationPolicy>>.Success(policies);
    }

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
            return GenericResult<IReadOnlyList<IEscalationPolicy>>.Failure(
                OperationsLog.EscalationPersistFailed(_logger, "Failed to query policies"));

        var policies = new List<IEscalationPolicy>();
        foreach (var header in (headers.Value ?? []).Where(c => !enabledOnly || c.IsEnabled))
        {
            var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!full.IsSuccess)
                return full.ToNewResult<IReadOnlyList<IEscalationPolicy>>();
            if (full.Value is not null)
                policies.Add(new EscalationPolicyRecord(full.Value));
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

    private async Task<IGenericResult<IEscalationPolicy?>> GetPolicyMatching(
        Func<IEscalationPolicyImplementationConfiguration, bool> predicate,
        CancellationToken cancellationToken)
    {
        var headers = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!headers.IsSuccess)
            return headers.ToNewResult<IEscalationPolicy?>();

        var header = (headers.Value ?? []).FirstOrDefault(c => c.IsEnabled && predicate(c));
        if (header is null)
            return GenericResult<IEscalationPolicy?>.Success(null);

        var full = await _provider.Get(header.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!full.IsSuccess)
            return full.ToNewResult<IEscalationPolicy?>();

        return GenericResult<IEscalationPolicy?>.Success(
            full.Value is null ? null : new EscalationPolicyRecord(full.Value));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IEscalationPolicy>> CreatePolicy(
        IEscalationPolicy policy,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(policy.Name))
            return GenericResult<IEscalationPolicy>.Failure(
                OperationsLog.EscalationPolicyNameRequired(_logger));

        OperationsLog.EscalationCreatingPolicy(_logger, policy.Name);

        var admitted = await EscalationRecipientAdmission.Admit(policy, _outboundAddresses, _recipientDomains, _logger, cancellationToken).ConfigureAwait(false);
        if (admitted.IsFailure)
            return admitted.ToNewResult<IEscalationPolicy>();

        var saved = await _provider
            .Create(BuildConfig(policy, id: null), EscalationPolicyDomain, EscalationPolicyDomain, policy.Name, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved.ToNewResult<IEscalationPolicy>();

        // Create writes the domain row and the implementation together and hands back neither: the
        // domain row's id is minted inside it. Read it back by the name it was written under.
        var written = await _provider.Get(policy.Name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.ToNewResult<IEscalationPolicy>();
        if (written.Value is null)
            return GenericResult<IEscalationPolicy>.Failure(
                OperationsLog.EscalationPersistFailed(_logger, "the policy is not readable by the name it was written under"));

        OperationsLog.EscalationPolicyCreated(_logger, written.Value.Id, policy.Name);
        return GenericResult<IEscalationPolicy>.Success(new EscalationPolicyRecord(written.Value));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IEscalationPolicy>> UpdatePolicy(
        Guid policyId,
        IEscalationPolicy policy,
        CancellationToken cancellationToken = default)
    {
        OperationsLog.EscalationUpdatingPolicy(_logger, policyId);

        var admitted = await EscalationRecipientAdmission.Admit(policy, _outboundAddresses, _recipientDomains, _logger, cancellationToken).ConfigureAwait(false);
        if (admitted.IsFailure)
            return admitted.ToNewResult<IEscalationPolicy>();

        var saveResult = await _provider
            .Update(BuildConfig(policy, id: policyId), EscalationPolicyDomain, EscalationPolicyDomain, policy.Name, cancellationToken)
            .ConfigureAwait(false);
        if (!saveResult.IsSuccess)
            return saveResult.ToNewResult<IEscalationPolicy>();

        var updated = await _provider.Get(policy.Name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!updated.IsSuccess)
            return updated.ToNewResult<IEscalationPolicy>();
        if (updated.Value is null)
            return GenericResult<IEscalationPolicy>.Failure(
                OperationsLog.EscalationPersistFailed(_logger, "the policy is not readable by the name it was written under"));

        OperationsLog.EscalationPolicyUpdated(_logger, policyId);
        return GenericResult<IEscalationPolicy>.Success(new EscalationPolicyRecord(updated.Value));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> DeletePolicy(
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        OperationsLog.EscalationDeletingPolicy(_logger, policyId);

        var result = await _provider.Delete(policyId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            return FailureCategory.IsMissing(result)
                ? result
                : GenericResult.Failure(OperationsLog.EscalationPersistFailed(_logger, "Failed to delete policy"));

        OperationsLog.EscalationPolicyDeleted(_logger, policyId);
        return GenericResult.Success();
    }

    internal static EscalationPolicyImplementationConfiguration BuildConfig(IEscalationPolicy policy, Guid? id)
        => new()
        {
            Id = id ?? NotYetMinted,
            Name = policy.Name,
            IsEnabled = policy.IsEnabled,
            WorkflowId = policy.WorkflowId,
            ScheduleId = policy.ScheduleId,
            MaxEscalationLevel = policy.MaxEscalationLevel,
            CooldownMinutes = policy.CooldownMinutes,
            MaxRetries = policy.MaxRetries,
            RetryDelaySeconds = policy.RetryDelaySeconds,
            Levels = policy.Levels.Select(level => new EscalationLevelConfiguration
            {
                Level = level.Level,
                Name = level.Name,
                DelayMinutes = level.DelayMinutes,
                NotificationChannel = level.NotificationChannel,
                Template = level.MessageTemplate,
                Severity = level.Severity,
                Recipients = level.Recipients.Select(recipient => new EscalationLevelRecipientConfiguration
                {
                    Name = recipient.Recipient,
                    Recipient = recipient.Recipient,
                    RecipientType = recipient.RecipientType
                }).ToList<EscalationLevelRecipientConfiguration>()
            }).ToList<EscalationLevelConfiguration>()
        };
}
