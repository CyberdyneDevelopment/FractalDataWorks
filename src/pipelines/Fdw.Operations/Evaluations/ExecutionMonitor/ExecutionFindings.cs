using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// What an ExecutionMonitor found on one subject (FDW-9502): the facts it measured, and the occurrences that hold, in the order they are reported. A fact it could not
/// measure is left out, so a rule that reads it is reported as not measured, never as false.
/// </summary>
internal sealed class ExecutionFindings
{
    private readonly List<string> _occurrences = [];

    /// <summary>Gets the facts measured, by name.</summary>
    public Dictionary<string, object?> Values { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the occurrence the measurement is of: the first that holds, as each was found; empty when none holds.</summary>
    public string Occurrence => _occurrences.FirstOrDefault() ?? string.Empty;

    /// <summary>Notes an occurrence that holds.</summary>
    /// <param name="occurrence">The occurrence: an execution Id, or a moment in round-trip form.</param>
    public void Holds(string occurrence) => _occurrences.Add(occurrence);

    /// <summary>Gets a fact as a flag.</summary>
    /// <param name="fact">The fact.</param>
    /// <returns>Its value; none when it was not measured.</returns>
    public bool? Flag(string fact) => Values.TryGetValue(fact, out var value) && value is bool flag ? flag : null;
}
