using System.Linq;
using Gherkin;
using Gherkin.Ast;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Gherkin's token matcher over the data test dialects, with one change (FDW-9686): a line after a step whose first word no keyword reads is a
/// step, not a syntax error, so the binding can say it is Undefined and why ("no keyword reads 'Sample'"). Every other line is matched as Gherkin
/// matches it.
/// </summary>
/// <remarks>
/// A line before a scenario's first step is the scenario's description, as Gherkin reads it: only a line after a step is taken as an unknown step.
/// The Gherkin parser asks for a step line before a tag, comment, empty or title line in that state, so those are left to it.
/// </remarks>
internal sealed class DataTestTokenMatcher : ITokenMatcher
{
    private static readonly string[] NotSteps = ["#", "@", "|", "\"\"\"", "```"];
    private static readonly char[] Blanks = [' ', '\t'];

    private readonly TokenMatcher _gherkin;
    private bool _afterStep;

    /// <summary>Initializes a new instance of the <see cref="DataTestTokenMatcher"/> class.</summary>
    /// <param name="dialects">The data test dialects.</param>
    public DataTestTokenMatcher(DataTestDialectProvider dialects)
    {
        _gherkin = new TokenMatcher(dialects);
    }

    /// <inheritdoc />
    public bool Match_StepLine(Token token)
    {
        if (_gherkin.Match_StepLine(token) || (_afterStep && MatchUnknownStep(token)))
        {
            _afterStep = true;
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public bool Match_FeatureLine(Token token) => Opens(_gherkin.Match_FeatureLine(token));

    /// <inheritdoc />
    public bool Match_RuleLine(Token token) => Opens(_gherkin.Match_RuleLine(token));

    /// <inheritdoc />
    public bool Match_BackgroundLine(Token token) => Opens(_gherkin.Match_BackgroundLine(token));

    /// <inheritdoc />
    public bool Match_ScenarioLine(Token token) => Opens(_gherkin.Match_ScenarioLine(token));

    /// <inheritdoc />
    public bool Match_ExamplesLine(Token token) => Opens(_gherkin.Match_ExamplesLine(token));

    /// <inheritdoc />
    public bool Match_EOF(Token token) => _gherkin.Match_EOF(token);

    /// <inheritdoc />
    public bool Match_Empty(Token token) => _gherkin.Match_Empty(token);

    /// <inheritdoc />
    public bool Match_Comment(Token token) => _gherkin.Match_Comment(token);

    /// <inheritdoc />
    public bool Match_TagLine(Token token) => _gherkin.Match_TagLine(token);

    /// <inheritdoc />
    public bool Match_DocStringSeparator(Token token) => _gherkin.Match_DocStringSeparator(token);

    /// <inheritdoc />
    public bool Match_TableRow(Token token) => _gherkin.Match_TableRow(token);

    /// <inheritdoc />
    public bool Match_Language(Token token) => _gherkin.Match_Language(token);

    /// <inheritdoc />
    public bool Match_Other(Token token) => _gherkin.Match_Other(token);

    /// <inheritdoc />
    public void Reset()
    {
        _afterStep = false;
        _gherkin.Reset();
    }

    // A title line (Scenario:, Examples:) starts a new block: the next line is its description until its first step.
    private bool Opens(bool matched)
    {
        if (matched) _afterStep = false;
        return matched;
    }

    private bool MatchUnknownStep(Token token)
    {
        var line = token.Line;
        if (line.IsEmpty() || NotSteps.Any(prefix => line.StartsWith(prefix)) || IsTitleLine(line)) return false;

        var text = line.GetLineText(-1);
        var space = text.IndexOfAny(Blanks);
        var word = space < 0 ? text : text.Substring(0, space);
        token.MatchedType = TokenType.StepLine;
        token.MatchedKeyword = word + " ";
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
            .Any(keyword => line.StartsWithTitleKeyword(keyword));
    }
}
