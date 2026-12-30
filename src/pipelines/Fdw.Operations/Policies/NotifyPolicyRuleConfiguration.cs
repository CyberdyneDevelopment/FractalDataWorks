using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Operations.Policies;

/// <summary>One notification rule a Notify policy sends (FDW-9493), workflow.NotifyPolicyRule, referred to by its Id.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class NotifyPolicyRuleConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the Id of the notification rule sent.</summary>
    public Guid NotificationRuleId { get; set; }

    /// <summary>Gets or sets the place of the rule in the policy's order, from 1.</summary>
    public int Ordinal { get; set; }
}
