using System;
using Fdw.Operations.Evaluations.Dates;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>The DateWindow evaluation an ExecutionMonitor's window refers to (FDW-9502), with the zone and kind found for it.</summary>
/// <param name="Configuration">The DateWindow evaluation's configuration.</param>
/// <param name="Zone">Its time zone.</param>
/// <param name="Kind">Its window's kind.</param>
public sealed record ExecutionMonitorWindow(DateWindowEvaluationConfiguration Configuration, TimeZoneInfo Zone, IDateWindowKind Kind);
