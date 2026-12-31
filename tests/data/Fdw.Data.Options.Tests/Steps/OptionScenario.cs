using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>
/// What one scenario holds between its steps: the list a select list option is applied to, the filter a comparison is added to, the rule path
/// being resolved, the stored row being applied and every result so far. Reqnroll hands the same instance to every step class of a scenario.
/// </summary>
internal sealed class OptionScenario
{
    /// <summary>The list as the scenario gave it; a step that applies a row "to the list as it was given" reads this one.</summary>
    public IReadOnlyList<string> Given { get; set; } = [];

    /// <summary>The list after the last row that was applied, which is the list the next row is applied to.</summary>
    public IReadOnlyList<string> Current { get; set; } = [];

    public SelectListOutcome? Outcome { get; private set; }

    public List<Result> Results { get; } = [];

    public Result? Last => Results.LastOrDefault();

    public FilterExpression Filter { get; set; } = new();

    public IReadOnlyList<string> RulePath { get; set; } = [];

    public Result<IRuleKind>? Resolved { get; set; }

    public DataOptionContext? Row { get; set; }

    public IReadOnlyList<string> Listed { get; set; } = [];

    /// <summary>Keeps a result of applying a row, and when it succeeded, the select list outcome and the list it holds.</summary>
    public void Record(Result<DataOptionOutcome> result)
    {
        Results.Add(result.WithoutValue());
        if (result.HasSucceeded(out var resultValue) && resultValue is SelectListOutcome outcome)
        {
            Outcome = outcome;
            Current = outcome.Values;
        }
    }
}
