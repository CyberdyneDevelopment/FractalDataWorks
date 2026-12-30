using System.Collections.Generic;
using System.Linq;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// One test case of a data test (FDW-9686): a scenario, or one Examples row of a Scenario Outline, with the Background steps before its own, as
/// Cucumber compiles it; each step bound or Undefined.
/// </summary>
public sealed class DataTestPickle
{
    /// <summary>Initializes a new instance of the <see cref="DataTestPickle"/> class.</summary>
    /// <param name="pickle">The Cucumber pickle.</param>
    /// <param name="steps">Its steps, bound.</param>
    public DataTestPickle(Pickle pickle, IReadOnlyList<DataTestPickleStep> steps)
    {
        Pickle = pickle;
        Steps = steps;
    }

    /// <summary>Gets the Cucumber pickle: its id, name, language and the ids of the scenario and Examples row it came from.</summary>
    public Pickle Pickle { get; }

    /// <summary>Gets the pickle's name, with any Examples values put in.</summary>
    public string Name => Pickle.Name;

    /// <summary>Gets its tags, the feature's, rule's, scenario's and Examples', as written (with the <c>@</c>).</summary>
    public IReadOnlyList<string> Tags => [.. Pickle.Tags.Select(tag => tag.Name)];

    /// <summary>Gets its steps, bound.</summary>
    public IReadOnlyList<DataTestPickleStep> Steps { get; }

    /// <summary>Gets whether any of its steps is Undefined.</summary>
    public bool HasUndefinedSteps => Steps.Any(step => step.IsUndefined);
}
