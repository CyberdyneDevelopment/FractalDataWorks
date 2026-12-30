using Fdw.Collections.Attributes;
using Fdw.Operations.Evaluations.Dates;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>
/// Gives the table of the DateWindowEvaluationDay rows, so the save and read cascade finds the child collection's container (FDW-9492). Without it a read or save of an evaluation
/// that holds such rows fails with NoChildCommandForType.
/// </summary>
[TypeOption(typeof(ConfigurationCommands), "DateWindowEvaluationDay")]
public sealed class DateWindowEvaluationDayConfigurationCommand : ConfigurationCommandBase<DateWindowEvaluationDayConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowEvaluationDayConfigurationCommand"/> class.</summary>
    public DateWindowEvaluationDayConfigurationCommand() : base("DateWindowEvaluationDay") { }
}
