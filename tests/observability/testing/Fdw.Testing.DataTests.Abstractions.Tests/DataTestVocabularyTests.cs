using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests;

/// <summary>
/// FDW-9686: building the vocabulary is the registration check. A word two keywords share, a structural Gherkin word, a language Gherkin does not
/// know or a phrase that cannot be read stops it with a Critical message.
/// </summary>
public sealed class DataTestVocabularyTests
{
    [Fact]
    public void TheShippedKeywordsAndThisProjectsOwnBuildOneVocabulary()
    {
        var vocabulary = DataTestVocabulary.FromKeywords(NullLogger<DataTestVocabularyTests>.Instance);

        vocabulary.IsSuccess.ShouldBeTrue();
        vocabulary.ShouldHaveSucceeded().Languages.AsEnumerable().ShouldBe(["en"]);
        vocabulary.ShouldHaveSucceeded().Keywords.Select(keyword => keyword.Name)
            .ShouldBe(["And", "Asterisk", "But", "Compare", "Expect", "Given", "Then", "Verify", "When"], ignoreOrder: true);
        vocabulary.ShouldHaveSucceeded().TryGetKeyword("en", "Compare", out var compare).ShouldBeTrue();
        compare!.Role.ShouldBe(DataTestStepRoles.Action);
        vocabulary.ShouldHaveSucceeded().TryGetKeyword("en", "compare", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Given")]
    [InlineData("given")]
    public void AWordAnotherKeywordStatesStopsRegistration(string word)
    {
        var built = Build(new ProbeDataTestKeyword("Clash", "en", word, [ProbeDataTestKeyword.ReadablePhrase()]));

        built.IsSuccess.ShouldBeFalse();
        var collision = built.Messages.ShouldHaveSingleItem();
        collision.Code.ShouldBe("DATATEST-61005");
        collision.Message.ShouldContain("'Clash' and 'Given' both state the word");
    }

    [Theory]
    [InlineData("Scenario")]
    [InlineData("Examples")]
    [InlineData("Scenario Outline")]
    [InlineData("Feature")]
    [InlineData("Background")]
    [InlineData("Rule")]
    [InlineData("Scenarios")]
    public void AStructuralGherkinWordStopsRegistration(string word)
    {
        var built = Build(new ProbeDataTestKeyword("Structure", "en", word, [ProbeDataTestKeyword.ReadablePhrase()]));

        built.IsSuccess.ShouldBeFalse();
        built.Messages.ShouldHaveSingleItem().Code.ShouldBe("DATATEST-61006");
    }

    [Fact]
    public void ALanguageGherkinDoesNotKnowStopsRegistration()
    {
        var built = Build(new ProbeDataTestKeyword("Elsewhere", "xx-nowhere", "Probe", [ProbeDataTestKeyword.ReadablePhrase()]));

        built.IsSuccess.ShouldBeFalse();
        built.Messages.ShouldContain(message => message.Code == "DATATEST-61003");
    }

    [Fact]
    public void APhraseThatUsesAParameterItDoesNotDeclareStopsRegistration()
    {
        var phrase = new DataTestPhrase("the probe {nothing}", [DataTestParameters.dataSet],
            arguments => new DataTestDataSetStep(arguments.Value<string>(DataTestParameters.dataSet)));

        phrase.Problems.Count.ShouldBe(2);
        var built = Build(new ProbeDataTestKeyword("Unreadable", "en", "Probe", [phrase]));

        built.IsSuccess.ShouldBeFalse();
        built.Messages.Select(message => message.Code).ShouldAllBe(code => code == "DATATEST-61007");
    }

    [Fact]
    public void AKeywordWithNoPhraseThatIsNoConjunctionStopsRegistration()
    {
        var built = Build(new ProbeDataTestKeyword("Mute", "en", "Mute", []));

        built.IsSuccess.ShouldBeFalse();
        built.Messages.ShouldHaveSingleItem().Code.ShouldBe("DATATEST-61008");
    }

    [Fact]
    public void NoKeywordsStopsRegistration()
    {
        var built = DataTestVocabulary.Build([], NullLogger<DataTestVocabularyTests>.Instance);

        built.IsSuccess.ShouldBeFalse();
        built.Messages.ShouldHaveSingleItem().Code.ShouldBe("DATATEST-61001");
    }

    private static Result<DataTestVocabulary> Build(IDataTestKeyword probe)
        => DataTestVocabulary.Build(new List<IDataTestKeyword>(DataTestKeywords.All()) { probe }, NullLogger<DataTestVocabularyTests>.Instance);
}
