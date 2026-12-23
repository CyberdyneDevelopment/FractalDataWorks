using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data.Abstractions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Fdw.Testing.DataTests.SourceGenerators.Tests;

/// <summary>FDW-9948: the tests a listed configurationSchema.json gives, and the build errors of one that is not complete.</summary>
public sealed class DataTestSchemaGeneratorTests
{
    private const string Key = """{ "Id": "k1", "Name": "K", "TypeId": "TYPE", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""";
    private const string OneField = """{ "Name": "Code", "IsNullable": true }""";

    [Theory]
    [InlineData("Physical")]
    [InlineData("Surrogate")]
    public void AKeyOverEveryRowHoldsEachValueOnce(string type)
        => Source(Schema(OneField, OfType(type))).ShouldContain("no two rows of the container \\\"S/dbo/T\\\" share \\\"Code\\\"");

    [Theory]
    [InlineData("Logical")]
    [InlineData("PrimaryKey")]
    [InlineData("Natural")]
    public void AKeyOfTheCurrentRowsReadsThemOnly(string type)
    {
        const string versioned = OneField + """, { "Name": "IsCurrent", "IsNullable": true }, { "Name": "IsDeleted", "IsNullable": true }""";

        Source(Schema(versioned, OfType(type)))
            .ShouldContain("no two rows of the container \\\"S/dbo/T\\\" that match IsCurrent == true AND IsDeleted == false share \\\"Code\\\"");
        Source(Schema(OneField, OfType(type))).ShouldContain("no two rows of the container \\\"S/dbo/T\\\" share \\\"Code\\\"");
    }

    [Theory]
    [InlineData("Foreign")]
    [InlineData("ValuesFrom")]
    [InlineData("Logical")]
    public void AKeyThatReferencesAnotherHoldsOnlyItsValues(string type)
    {
        var source = Source(Schema(OneField, OfType("Physical") + "," + Referencing(type, "K1")));

        source.ShouldContain("every \\\"Code\\\" of the container \\\"S/dbo/T\\\" is held by \\\"Code\\\" of the container \\\"S/dbo/T\\\"");
        source.ShouldNotContain("key R holds each");
    }

    [Theory]
    [InlineData("Join")]
    [InlineData("PropertyCollection")]
    public void AKeyThatStatesNoConstraintGivesNoTest(string type)
    {
        var run = Run(Schema(OneField, OfType(type)));

        run.Diagnostics.ShouldBeEmpty();
        run.GeneratedTrees.ShouldBeEmpty();
    }

    [Fact]
    public void ARequiredFieldIsNeverEmpty()
        => Source(Schema("""{ "Name": "Code", "IsNullable": false }""", string.Empty))
            .ShouldContain("no row of the container \\\"S/dbo/T\\\" is empty in \\\"Code\\\"");

    // A key type added to the collection without a rule in the generator is a build error for every package that declares one.
    [Fact]
    public void EveryKeyTypeHasARule()
    {
        foreach (var type in KeyTypes.All())
            Run(Schema(OneField, OfType("Physical") + "," + Referencing(type.Name, "k1"))).Diagnostics.ShouldBeEmpty(type.Name);
    }

    [Theory]
    [InlineData("not json", "FDWDT004")]
    [InlineData("{}", "FDWDT004")]
    [InlineData("""{ "ConfigurationSchema": {} }""", "FDWDT004")]
    public void ATextThatIsNoSchemaIsABuildError(string text, string id)
    {
        var problem = Run(text).Diagnostics.ShouldHaveSingleItem();

        problem.Id.ShouldBe(id);
        problem.Severity.ShouldBe(DiagnosticSeverity.Error);
        problem.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("configurationSchema.json");
    }

    [Theory]
    [InlineData("""{ "Name": "K", "TypeId": "Physical", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "has no Id")]
    [InlineData("""{ "Id": "k1", "Name": "K", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "has no TypeId")]
    [InlineData("""{ "Id": "k1", "TypeId": "Physical", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "has no Name")]
    [InlineData("""{ "Id": "k1", "Name": "K", "TypeId": "Physical" }""", "has no KeyFields")]
    [InlineData("""{ "Id": "k1", "Name": "K", "TypeId": "Physical", "KeyFields": [ { "Name": "Code" } ] }""", "with no Ordinal")]
    [InlineData("""{ "Id": "k1", "Name": "K", "TypeId": "Physical", "KeyFields": [ { "Name": "Gone", "Ordinal": 0 } ] }""", "does not declare")]
    [InlineData("""{ "Id": "k1", "Name": "K", "TypeId": "Other", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "for which no test is known")]
    [InlineData("""{ "Id": "k1", "Name": "K", "TypeId": "Foreign", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "has no ReferencedKeyId")]
    [InlineData(
        """{ "Id": "k1", "Name": "K", "TypeId": "Foreign", "ReferencedKeyId": "k9", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""", "is not in the file")]
    public void AKeyThatIsNotCompleteIsABuildErrorThatHoldsTheEntry(string key, string reason)
    {
        var run = Run(Schema(OneField, key));

        var problem = run.Diagnostics.ShouldHaveSingleItem();
        problem.Id.ShouldBe("FDWDT005");
        problem.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain(reason);
        problem.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("S/dbo/T");
        run.GeneratedTrees.ShouldBeEmpty();
    }

    [Fact]
    public void AFieldThatDoesNotSayWhetherItIsNullableIsABuildError()
        => Run(Schema("""{ "Name": "Code" }""", string.Empty)).Diagnostics.ShouldHaveSingleItem()
            .GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("IsNullable");

    [Fact]
    public void AFileOfAnotherNameIsNotRead()
        => Run("not json", "other.json").Diagnostics.ShouldBeEmpty();

    private static string OfType(string type) => Key.Replace("TYPE", type, StringComparison.Ordinal);

    private static string Referencing(string type, string referenced)
        => $$"""{ "Id": "k2", "Name": "R", "TypeId": "{{type}}", "ReferencedKeyId": "{{referenced}}", "KeyFields": [ { "Name": "Code", "Ordinal": 0 } ] }""";

    private static string Schema(string fields, string keys)
        => "{ \"ConfigurationSchema\": { \"DataStores\": [ { \"Name\": \"S\", \"Paths\": [ { \"Name\": \"dbo\", \"Containers\": [ { \"Name\": \"T\", \"Fields\": [ "
            + fields + " ], \"Keys\": [ " + keys + " ] } ] } ] } ] } }";

    private static string Source(string schema)
    {
        var run = Run(schema);
        run.Diagnostics.ShouldBeEmpty();
        return run.GeneratedTrees.ShouldHaveSingleItem().ToString();
    }

    private static GeneratorDriverRunResult Run(string text, string fileName = "configurationSchema.json")
        => CSharpGeneratorDriver.Create(
                [new DataTestSchemaGenerator().AsSourceGenerator()], [new ListedFile("/project/" + fileName, text)],
                CSharpParseOptions.Default, new StatedOptions())
            .RunGenerators(CSharpCompilation.Create("Listed"), TestContext.Current.CancellationToken)
            .GetRunResult();

    private sealed class ListedFile(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    // What the test package's props state for a project.
    private sealed class StatedOptions : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Properties();

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Properties : AnalyzerConfigOptions
        {
            private static readonly ImmutableDictionary<string, string> Stated = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["build_property.ProjectDir"] = "/project/",
                ["build_property.RootNamespace"] = "Listed",
                ["build_property.FdwDataTestLanguage"] = "en",
                ["build_property.FdwDataTestMessagesFolder"] = "DataTestMessages",
            }.ToImmutableDictionary(StringComparer.Ordinal);

            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => Stated.TryGetValue(key, out value);
        }
    }
}
