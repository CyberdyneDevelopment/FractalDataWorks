using System.Diagnostics.CodeAnalysis;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Notifications.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>The Notify policy type (FDW-9493). Sends the policy's notification rules once, in their order, when its rule fires.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "Notify")]
public sealed class NotifyPolicyType : PolicyTypeOptionBase<NotifyPolicy, NotifyPolicyFactory, NotifyPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyType"/> class.</summary>
    public NotifyPolicyType()
        : base(
            "Notify",
            "Notify",
            "Sends the policy's notification rules once, in their order, when its rule fires.",
            actsOn: ["PipelineRun", "ComponentRun", "RunQueue", "ScheduleFire", "DataSetRead", "ConnectionCheck", "PipelineWatch", "ScheduleWatch"],
            actsAt: "OnFire",
            configurationFields: [
                new(
                    "Rules",
                    typeof(NotifyPolicyRuleConfiguration),
                    true,
                    "The notification rules to send, by Id, in their order; at least one.",
                    [],
                    ConfigurationFieldKinds.ByName("ObjectList"),
                    [
                        new ConfigurationMember(
                            "NotificationRuleId", typeof(Guid), true, "The notification rule to send.", [],
                            ConfigurationFieldKinds.ByName("Reference"), [], new ConfigurationFieldReference(ConfigurationReferenceDomains.ByName("NotificationRule"), [])),
                        new ConfigurationMember("Ordinal", typeof(int), true, "The place in the order the rules are sent in, from 1; each rule of the policy states a different one.", []),
                    ],
                    null),
            ])
    {
    }

    /// <summary>Refuses a Notify policy that sends a notification rule that does not exist (FDW-9493): a rule is referred to by its Id.</summary>
    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Check(IPolicyImplementationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not NotifyPolicyConfiguration notify)
        {
            return Invalid(configuration, "it is not a Notify policy's configuration", logger);
        }

        if (services.GetService<INotificationRuleConfigurationProvider>() is not { } rules)
        {
            return Failure.From(
                OperationsResultCodes.ByName("PolicyServiceMissing"),
                logger,
                ResultDetails.Create().With("Service", nameof(INotificationRuleConfigurationProvider)).With("PolicyType", Name).With("Policy", configuration.Name));
        }

        foreach (var rule in notify.Rules)
        {
            var found = (await rules.Get(rule.NotificationRuleId, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
            if (!found.HasSucceeded(out var foundValue))
            {
                return found.PassUp();
            }

            if (foundValue is null)
            {
                return Invalid(configuration, $"its notification rule {rule.NotificationRuleId:D} (ordinal {rule.Ordinal}) does not exist", logger);
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20024)]
    private static Result Invalid(IPolicyImplementationConfiguration configuration, string reason, ILogger logger)
        => Failure.From(
            OperationsResultCodes.ByName("PolicyConfigurationInvalid"), logger, ResultDetails.Create().With("Policy", configuration.Name).With("Reason", reason));
}
