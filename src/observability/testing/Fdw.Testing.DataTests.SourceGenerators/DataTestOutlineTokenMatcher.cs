using System;
using System.Linq;
using Gherkin;
using Gherkin.Ast;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>
/// Reads the structure of a feature without its step words. The words are the keyword collection's, which a test project may add to and which the
/// generator cannot run, so every other line inside a scenario or background is read as a step. The generator reads no step it matched.
/// </summary>
internal sealed class DataTestOutlineTokenMatcher : ITokenMatcher
{
    private static readonly string[] NotSteps = ["#", "@", "|", "\"\"\"", "```"];
    private static readonly char[] Blanks = [' ', '\t'];

    private readonly TokenMatcher _gherkin;
    private bool _inSteps;

    public DataTestOutlineTokenMatcher(IGherkinDialectProvider dialects)
    {
        _gherkin = new TokenMatcher(dialects);
    }

    public bool Match_StepLine(Token token) => _gherkin.Match_StepLine(token) || (_inSteps && MatchOtherStep(token));

    public bool Match_FeatureLine(Token token) => Opens(_gherkin.Match_FeatureLine(token), steps: false);

    public bool Match_RuleLine(Token token) => Opens(_gherkin.Match_RuleLine(token), steps: false);

    public bool Match_BackgroundLine(Token token) => Opens(_gherkin.Match_BackgroundLine(token), steps: true);

    public bool Match_ScenarioLine(Token token) => Opens(_gherkin.Match_ScenarioLine(token), steps: true);

    public bool Match_ExamplesLine(Token token) => Opens(_gherkin.Match_ExamplesLine(token), steps: false);

    public bool Match_EOF(Token token) => _gherkin.Match_EOF(token);

    public bool Match_Empty(Token token) => _gherkin.Match_Empty(token);

    public bool Match_Comment(Token token) => _gherkin.Match_Comment(token);

    public bool Match_TagLine(Token token) => _gherkin.Match_TagLine(token);

    public bool Match_DocStringSeparator(Token token) => _gherkin.Match_DocStringSeparator(token);

    public bool Match_TableRow(Token token) => _gherkin.Match_TableRow(token);

    public bool Match_Language(Token token) => _gherkin.Match_Language(token);

    public bool Match_Other(Token token) => _gherkin.Match_Other(token);

    public void Reset()
    {
        _inSteps = false;
        _gherkin.Reset();
    }

    private bool Opens(bool matched, bool steps)
    {
        if (matched) _inSteps = steps;
        return matched;
    }

    private bool MatchOtherStep(Token token)
    {
        var line = token.Line;
        if (line.IsEmpty() || NotSteps.Any(line.StartsWith) || IsTitleLine(line)) return false;

        var text = line.GetLineText(-1);
        var space = text.IndexOfAny(Blanks);
        token.MatchedType = TokenType.StepLine;
        token.MatchedKeyword = (space < 0 ? text : text.Substring(0, space)) + " ";
        token.MatchedText = space < 0 ? string.Empty : text.Substring(space).Trim();
        token.MatchedGherkinDialect = _gherkin.CurrentDialect;
        token.MatchedIndent = line.Indent;
        token.Location = new Location(token.Location.Line, line.Indent + 1);
        return true;
    }

    private bool IsTitleLine(GherkinLine line)
    {
        var dialect = _gherkin.CurrentDialect;
        return dialect.FeatureKeywords.Concat(dialect.RuleKeywords).Concat(dialect.BackgroundKeywords).Concat(dialect.ScenarioKeywords)
            .Concat(dialect.ScenarioOutlineKeywords).Concat(dialect.ExamplesKeywords)
            .Any(line.StartsWithTitleKeyword);
    }
}
