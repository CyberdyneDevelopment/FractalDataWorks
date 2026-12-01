using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the Evaluation configuration records (FDW-3936).</summary>
[TypeOption(typeof(ConfigurationCommands), "Evaluation")]
public sealed class EvaluationConfigurationCommand : ConfigurationCommandBase<EvaluationImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationCommand"/> class.</summary>
    public EvaluationConfigurationCommand() : base("Evaluation") { }
}
