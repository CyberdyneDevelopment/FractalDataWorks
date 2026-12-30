using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>States that <see cref="DateWindowEvaluationDayConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DateWindowEvaluationDayConfiguration")]
public sealed class DateWindowEvaluationDayConfigurationNoValidation : UnvalidatedConfiguration<DateWindowEvaluationDayConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowEvaluationDayConfigurationNoValidation"/> class.</summary>
    public DateWindowEvaluationDayConfigurationNoValidation()
        : base("DateWindowEvaluationDayConfiguration", "A DateWindow evaluation's days are child rows its type writes from the Days member it read and checked: each a WeekDays option, none twice, at least one for a Recurring window (RecurringDateWindowKind). They are never written on their own.")
    {
    }
}
