using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the EvaluationRule configuration records (FDW-3936).</summary>
[TypeOption(typeof(ConfigurationCommands), "EvaluationRule")]
public sealed class EvaluationRuleConfigurationCommand : ConfigurationCommandBase<EvaluationRuleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationRuleConfigurationCommand"/> class.</summary>
    public EvaluationRuleConfigurationCommand() : base("EvaluationRule") { }
}
