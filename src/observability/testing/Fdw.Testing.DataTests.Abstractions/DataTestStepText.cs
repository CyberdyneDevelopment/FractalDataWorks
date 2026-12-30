namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// What a keyword's grammar reads: the text of a step after its keyword, and the data table or doc string under it, with any Scenario Outline
/// values already put in.
/// </summary>
public sealed class DataTestStepText
{
    /// <summary>Initializes a new instance of the <see cref="DataTestStepText"/> class.</summary>
    /// <param name="text">The text after the keyword.</param>
    /// <param name="table">The data table under the step, or <see langword="null"/> when it has none.</param>
    /// <param name="docString">The doc string under the step, or <see langword="null"/> when it has none.</param>
    public DataTestStepText(string text, DataTestTable? table, string? docString)
    {
        Text = text;
        Table = table;
        DocString = docString;
    }

    /// <summary>Gets the text after the keyword.</summary>
    public string Text { get; }

    /// <summary>Gets the data table under the step, or <see langword="null"/> when it has none.</summary>
    public DataTestTable? Table { get; }

    /// <summary>Gets the doc string under the step, or <see langword="null"/> when it has none.</summary>
    public string? DocString { get; }
}
