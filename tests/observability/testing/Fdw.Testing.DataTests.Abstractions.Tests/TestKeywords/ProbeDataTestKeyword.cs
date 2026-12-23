using System.Collections.Generic;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;

/// <summary>
/// A keyword built in a test and handed to <see cref="DataTestVocabulary.Build"/> only, never registered: a word that collides, a structural word,
/// an unknown language, a phrase that cannot be read. Registering it would break the collection every other test reads.
/// </summary>
internal sealed class ProbeDataTestKeyword : DataTestKeywordBase
{
    private readonly IDataTestStepRole _role;
    private readonly IReadOnlyList<DataTestPhrase> _phrases;

    /// <summary>Initializes a new instance of the <see cref="ProbeDataTestKeyword"/> class.</summary>
    /// <param name="name">The keyword's name.</param>
    /// <param name="language">The language of its word.</param>
    /// <param name="word">Its word.</param>
    /// <param name="phrases">Its phrases.</param>
    public ProbeDataTestKeyword(string name, string language, string word, IReadOnlyList<DataTestPhrase> phrases)
        : base(name, [new DataTestKeywordWord(language, word)], [])
    {
        _role = DataTestStepRoles.Context;
        _phrases = phrases;
    }

    /// <inheritdoc />
    public override IDataTestStepRole Role => _role;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases;

    /// <summary>A phrase that reads: <c>the probe "&lt;dataSet&gt;"</c>.</summary>
    /// <returns>The phrase.</returns>
    public static DataTestPhrase ReadablePhrase()
        => new("the probe {dataSet}", [DataTestParameters.dataSet], arguments => new DataTestDataSetStep(arguments.Value<string>(DataTestParameters.dataSet)));
}
