using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// A data test keyword (FDW-9686): the first word of a step line, as Given or Compare. It states its words per language, its role in a scenario,
/// and its grammar: the phrases it reads the rest of the line by, and the parameters those phrases read. Parsing is pure (no I/O, no connection,
/// no clock), so a runtime interpreter and a compile-time source generator read the same keywords.
/// </summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IDataTestKeyword : ITypeOption<int, IDataTestKeyword>
{
    /// <summary>Gets the keyword's role. A conjunction (And, But, <c>*</c>) is read by the keyword of the step before it.</summary>
    IDataTestStepRole Role { get; }

    /// <summary>Gets the languages the keyword states words for. Empty for a keyword written the same in every language, as <c>*</c>.</summary>
    IReadOnlyList<string> Languages { get; }

    /// <summary>Gets the words the keyword is written with in <paramref name="language"/>.</summary>
    /// <param name="language">The language, as Gherkin's <c># language:</c> header states it.</param>
    /// <returns>The words; empty when it states none in that language.</returns>
    IReadOnlyList<string> WordsIn(string language);

    /// <summary>Gets the phrases the keyword reads a step by; empty for a conjunction, which takes the phrases of the step before it.</summary>
    IReadOnlyList<DataTestPhrase> Phrases { get; }

    /// <summary>Gets every parameter its phrases read: what a host shows in a form or an editor's completion.</summary>
    IReadOnlyList<IDataTestParameter> Parameters { get; }

    /// <summary>Reads the text after the keyword, and the data table under it, into a typed step.</summary>
    /// <param name="text">The step text.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The typed step, or the refusal saying why the grammar does not read the text.</returns>
    Result<IDataTestStep> Parse(DataTestStepText text, ILogger logger);
}
