using System.Collections.Generic;
using System.Linq;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// A data test feature, read (FDW-9686): the Gherkin document as the Cucumber <c>Gherkin</c> package gives it, in Cucumber messages form, and its
/// pickles, each step bound to a typed step or Undefined with the reason. A feature with Undefined steps is still read, so a suite can be written
/// ahead of its steps.
/// </summary>
public sealed class DataTestDocument
{
    /// <summary>Initializes a new instance of the <see cref="DataTestDocument"/> class.</summary>
    /// <param name="gherkinDocument">The Gherkin document.</param>
    /// <param name="pickles">Its pickles, bound.</param>
    public DataTestDocument(GherkinDocument gherkinDocument, IReadOnlyList<DataTestPickle> pickles)
    {
        GherkinDocument = gherkinDocument;
        Pickles = pickles;
    }

    /// <summary>Gets the Gherkin document: the feature, its rules, backgrounds, scenarios, examples, steps, tags and comments.</summary>
    public GherkinDocument GherkinDocument { get; }

    /// <summary>Gets the pickles: one per scenario and per Examples row, in the order Cucumber compiles them.</summary>
    public IReadOnlyList<DataTestPickle> Pickles { get; }

    /// <summary>Gets every Undefined step of every pickle.</summary>
    public IReadOnlyList<DataTestPickleStep> UndefinedSteps => [.. Pickles.SelectMany(pickle => pickle.Steps).Where(step => step.IsUndefined)];
}
