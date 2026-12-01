using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the EvaluationRuleNotification configuration records (FDW-3936).</summary>
[TypeOption(typeof(ConfigurationCommands), "EvaluationRuleNotification")]
public sealed class EvaluationRuleNotificationConfigurationCommand : ConfigurationCommandBase<EvaluationRuleNotificationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationRuleNotificationConfigurationCommand"/> class.</summary>
    public EvaluationRuleNotificationConfigurationCommand() : base("EvaluationRuleNotification") { }
}
