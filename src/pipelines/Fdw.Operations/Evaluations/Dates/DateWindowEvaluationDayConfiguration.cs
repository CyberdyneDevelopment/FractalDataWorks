using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>A day a Recurring DateWindow evaluation is open on (FDW-9500), workflow.DateWindowEvaluationDay.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class DateWindowEvaluationDayConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the day, the name of a <see cref="WeekDays"/> option.</summary>
    public string Day { get; set; } = string.Empty;
}
