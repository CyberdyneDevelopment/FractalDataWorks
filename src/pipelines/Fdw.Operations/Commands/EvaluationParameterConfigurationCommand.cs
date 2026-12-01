using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the EvaluationParameter configuration records (FDW-3935).</summary>
[TypeOption(typeof(ConfigurationCommands), "EvaluationParameter")]
public sealed class EvaluationParameterConfigurationCommand : ConfigurationCommandBase<EvaluationParameterConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationParameterConfigurationCommand"/> class.</summary>
    public EvaluationParameterConfigurationCommand() : base("EvaluationParameter") { }
}
