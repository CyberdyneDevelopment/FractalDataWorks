using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The shape of a DateWindow evaluation's window (FDW-9500): which members it states, and how it finds the occurrence that holds a moment.</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IDateWindowKind : ITypeOption<int, IDateWindowKind>
{
    /// <summary>What is wrong with a window of this kind: each a sentence, none when the window is well formed.</summary>
    /// <param name="window">The evaluation's configuration.</param>
    /// <returns>The faults, empty when there is none.</returns>
    IReadOnlyList<string> Faults(DateWindowEvaluationConfiguration window);

    /// <summary>The occurrence of the window that holds <paramref name="at"/>, or the next one when none holds it.</summary>
    /// <param name="window">The evaluation's configuration, which <see cref="Faults"/> finds well formed.</param>
    /// <param name="at">The moment of what is judged.</param>
    /// <param name="zone">The evaluation's time zone.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The occurrence; a failure (<c>DateWindowInvalid</c>) for a window that states too little to have one.</returns>
    Result<DateWindowOccurrence> Locate(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger);

    /// <summary>The newest occurrence of the window that ended at or before <paramref name="at"/> (FDW-9502), which an ExecutionMonitor reads to say a window had no run.</summary>
    /// <param name="window">The evaluation's configuration, which <see cref="Faults"/> finds well formed.</param>
    /// <param name="at">The moment judged.</param>
    /// <param name="zone">The evaluation's time zone.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>That occurrence, alone; empty when none has ended yet.</returns>
    Result<IReadOnlyList<DateWindowOccurrence>> LastEnded(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger);
}
