using System.Collections.Generic;
using System.Linq;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The step words of one language's Gherkin dialect, gathered from the keywords' words by their roles. The Cucumber parser reads a step line by
/// these words; Gherkin's structural words (Feature, Scenario, Examples) come from Gherkin's own dialect of the language.
/// </summary>
public sealed class DataTestDialectWords
{
    private readonly List<string> _context = [];
    private readonly List<string> _action = [];
    private readonly List<string> _outcome = [];
    private readonly List<string> _conjunction = [];

    /// <summary>Adds a word of a context keyword (Gherkin's Given slot).</summary>
    /// <param name="word">The word.</param>
    public void AddContext(string word) => _context.Add(word);

    /// <summary>Adds a word of an action keyword (Gherkin's When slot).</summary>
    /// <param name="word">The word.</param>
    public void AddAction(string word) => _action.Add(word);

    /// <summary>Adds a word of an outcome keyword (Gherkin's Then slot).</summary>
    /// <param name="word">The word.</param>
    public void AddOutcome(string word) => _outcome.Add(word);

    /// <summary>Adds a word of a conjunction keyword (Gherkin's And slot).</summary>
    /// <param name="word">The word.</param>
    public void AddConjunction(string word) => _conjunction.Add(word);

    /// <summary>Gets the context words as the parser matches them: each followed by a space.</summary>
    internal string[] ContextWords => Spaced(_context);

    /// <summary>Gets the action words as the parser matches them.</summary>
    internal string[] ActionWords => Spaced(_action);

    /// <summary>Gets the outcome words as the parser matches them.</summary>
    internal string[] OutcomeWords => Spaced(_outcome);

    /// <summary>Gets the conjunction words as the parser matches them.</summary>
    internal string[] ConjunctionWords => Spaced(_conjunction);

    // Why the space: Gherkin's dialects state a step keyword with the space that ends it ("Given "), and its matcher reads the line's start by it.
    private static string[] Spaced(List<string> words) => [.. words.Select(word => word + " ")];
}
