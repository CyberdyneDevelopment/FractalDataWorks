using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>Names the table of the EvaluationFilterGroup configuration records (FDW-3936).</summary>
[TypeOption(typeof(ConfigurationCommands), "EvaluationFilterGroup")]
public sealed class EvaluationFilterGroupConfigurationCommand : ConfigurationCommandBase<EvaluationFilterGroupConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationFilterGroupConfigurationCommand"/> class.</summary>
    public EvaluationFilterGroupConfigurationCommand() : base("EvaluationFilterGroup") { }
}
