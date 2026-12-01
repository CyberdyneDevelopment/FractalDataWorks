using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the EvaluationFilterCondition configuration records (FDW-3936).</summary>
[TypeOption(typeof(ConfigurationCommands), "EvaluationFilterCondition")]
public sealed class EvaluationFilterConditionConfigurationCommand : ConfigurationCommandBase<EvaluationFilterConditionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationFilterConditionConfigurationCommand"/> class.</summary>
    public EvaluationFilterConditionConfigurationCommand() : base("EvaluationFilterCondition") { }
}
