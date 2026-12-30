using System.Diagnostics.CodeAnalysis;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Abstractions.TypeCollections.Escalation;
using Fdw.Operations.Escalation;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>The Alert policy type (FDW-9493). Raises an alert that walks the policy's levels until a person acknowledges or resolves it (the escalation policy before 1.9).</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "Alert")]
public sealed class AlertPolicyType : PolicyTypeOptionBase<AlertPolicy, AlertPolicyFactory, AlertPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyType"/> class.</summary>
    public AlertPolicyType()
        : base(
            "Alert",
            "Alert",
            "Raises an alert that walks the policy's levels until a person acknowledges or resolves it (the escalation policy before 1.9).",
            actsOn: ["PipelineRun", "ComponentRun", "RunQueue", "ScheduleFire", "DataSetRead", "ConnectionCheck", "PipelineWatch", "ScheduleWatch"],
            actsAt: "OnFire",
            configurationFields: [
                new("IsEnabled", typeof(bool), true, "Whether an alert may be raised on the policy.", []),
                new("ItemType", typeof(string), false, "The kind of execution item the policy applies to; stated none, it applies to every kind.", []),
                new(
                    "WorkflowId", typeof(Guid), false, "The pipeline the policy applies to; stated none, it applies to every pipeline.", [],
                    ConfigurationFieldKinds.ByName("Reference"), [], new ConfigurationFieldReference(ConfigurationReferenceDomains.ByName("Pipeline"), [])),
                new(
                    "ScheduleId", typeof(Guid), false, "The schedule the policy applies to; stated none, it applies to every schedule.", [],
                    ConfigurationFieldKinds.ByName("Reference"), [], new ConfigurationFieldReference(ConfigurationReferenceDomains.ByName("Schedule"), [])),
                new("MaxEscalationLevel", typeof(int), true, "The highest level the alert climbs to.", []),
                new("CooldownMinutes", typeof(int), true, "The minutes after an alert is resolved before the policy raises another on the same subject.", []),
                new("ConditionExpression", typeof(string), false, "A condition on the execution that must hold for the policy to raise an alert; stated none, every execution does.", []),
                new("MaxRetries", typeof(int), true, "How many times the alert's notification is retried before the alert escalates.", []),
                new("RetryDelaySeconds", typeof(int), true, "The seconds between retries of the alert's notification.", []),
                new(
                    "Levels",
                    typeof(AlertPolicyLevelConfiguration),
                    true,
                    "The levels: who is sent what, and how long after the alert was raised.",
                    [],
                    ConfigurationFieldKinds.ByName("ObjectList"),
                    [
                        new ConfigurationMember("Name", typeof(string), true, "The level's name.", []),
                        new ConfigurationMember("Level", typeof(int), true, "The level's number, from 1.", []),
                        new ConfigurationMember("DelayMinutes", typeof(int), true, "The minutes after the alert was raised before the level is sent, 0 or more.", []),
                        new ConfigurationMember("NotificationChannel", typeof(string), true, "The channel the level sends through, as a notification service of the host names it.", []),
                        new ConfigurationMember(
                            "Recipients",
                            typeof(AlertPolicyLevelRecipientConfiguration),
                            true,
                            "Who the level sends to.",
                            [],
                            ConfigurationFieldKinds.ByName("ObjectList"),
                            [
                                new ConfigurationMember("Name", typeof(string), true, "The recipient's name.", []),
                                new ConfigurationMember("Recipient", typeof(string), true, "The address: an email address, a channel, a webhook URL, an integration key or a phone number, as the recipient type says.", []),
                                new ConfigurationMember("RecipientType", typeof(string), true, "How the address is read.", [.. EscalationRecipientTypes.All().Select(type => type.Name)]),
                            ],
                            null),
                        new ConfigurationMember("Template", typeof(string), false, "The notification template the level sends with; stated none, the channel's own.", []),
                        new ConfigurationMember("Severity", typeof(string), true, "How severe the notification is.", [.. EscalationSeverities.All().Select(severity => severity.Name)]),
                    ],
                    null),
            ])
    {
    }

    /// <summary>Admits each recipient of each level against the outbound address and recipient domain policies (FDW-9223), as the escalation service did before 1.9.</summary>
    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Check(IPolicyImplementationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not IAlertPolicyConfiguration alert)
        {
            return Failure.From(
                OperationsResultCodes.ByName("PolicyConfigurationInvalid"), logger, ResultDetails.Create().With("Policy", configuration.Name).With("Reason", "it is not an Alert policy's configuration"));
        }

        if (services.GetService<IOutboundAddressPolicy>() is not { } addresses)
        {
            return Missing(configuration, nameof(IOutboundAddressPolicy), logger);
        }

        if (services.GetService<IRecipientDomainPolicy>() is not { } domains)
        {
            return Missing(configuration, nameof(IRecipientDomainPolicy), logger);
        }

        return await EscalationRecipientAdmission.Admit(new EscalationPolicyRecord(alert), addresses, domains, logger, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes(60014)]
    private Result Missing(IPolicyImplementationConfiguration configuration, string service, ILogger logger)
        => Failure.From(
            OperationsResultCodes.ByName("PolicyServiceMissing"), logger, ResultDetails.Create().With("Service", service).With("PolicyType", Name).With("Policy", configuration.Name));
}
