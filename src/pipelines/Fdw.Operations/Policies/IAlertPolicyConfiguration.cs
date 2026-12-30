using Fdw.Operations.Abstractions.Policies;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Operations.Policies;

/// <summary>What an Alert policy carries (FDW-9493; the escalation policy before 1.9): when an alert is raised and how it climbs its levels.</summary>
public interface IAlertPolicyConfiguration : IPolicyImplementationConfiguration
{


    /// <summary>Gets or sets the Alert policy IsEnabled.</summary>
    bool IsEnabled { get; set; }

    /// <summary>Gets or sets the Alert policy ItemType.</summary>
    string? ItemType { get; set; }

    /// <summary>Gets or sets the Alert policy WorkflowId.</summary>
    Guid? WorkflowId { get; set; }

    /// <summary>Gets or sets the Alert policy ScheduleId.</summary>
    Guid? ScheduleId { get; set; }

    /// <summary>Gets or sets the Alert policy MaxEscalationLevel.</summary>
    int MaxEscalationLevel { get; set; }

    /// <summary>Gets or sets the Alert policy CooldownMinutes.</summary>
    int CooldownMinutes { get; set; }

    /// <summary>Gets or sets the Alert policy ConditionExpression.</summary>
    string? ConditionExpression { get; set; }

    /// <summary>Gets or sets the Alert policy MaxRetries.</summary>
    int MaxRetries { get; set; }

    /// <summary>Gets or sets the Alert policy RetryDelaySeconds.</summary>
    int RetryDelaySeconds { get; set; }

    /// <summary>Gets or sets the Alert policy Levels.</summary>
    IList<AlertPolicyLevelConfiguration> Levels { get; set; }
}
