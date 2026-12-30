using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the HoldNewRuns policy type (workflow.HoldNewRunsPolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "HoldNewRunsPolicyConfiguration")]
public sealed class HoldNewRunsPolicyConfigurationCommand : ConfigurationCommandBase<HoldNewRunsPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicyConfigurationCommand"/> class.</summary>
    public HoldNewRunsPolicyConfigurationCommand() : base("HoldNewRunsPolicyConfiguration") { }
}
