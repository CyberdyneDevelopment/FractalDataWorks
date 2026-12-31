using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// Every type option publishes its collection, its name and, where it can be read, its declared Id as an assembly attribute
/// (FDW-5893), so a reader that has only metadata can find a named result code's number by collection and name.
/// </summary>
/// <remarks>
/// Each test runs the real generator and reads the attributes of the compilation it leaves, never the text it wrote, so what is
/// checked is what a reference to the assembly shows.
/// </remarks>
public class DeclaredTypeOptionIdsGeneratorTests
{
    private const string Header = """
        using Fdw.Collections;
        using Fdw.Collections.Attributes;

        namespace Test;
        """;

    private const string GateBase = """
        public abstract class GateBase : TypeOptionBase<int, GateBase>
        {
            protected GateBase([TypeOptionId] int number, string name) : base(number, name) { }
        }

        [TypeCollection(typeof(GateBase), typeof(GateBase), typeof(Gates))]
        public partial class Gates : TypeCollectionBase<GateBase, GateBase>
        {
        }
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnOptionOverAMarkedBasePublishesItsLiteralId()
    {
        var (output, diagnostics) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(Gate("One", "7, \"One\"")));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Gates|One|7"]);
        DeclaredIdsKit.FilesEmitted(output).ShouldBe(1);
        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AConstIdIsPublishedAsItsValue()
    {
        var numbers = """
            public static class Numbers
            {
                public const int Seven = 7;
            }
            """;

        var (output, _) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(numbers, Gate("One", "Numbers.Seven, \"One\"")));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Gates|One|7"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnIdPassedByNameIsPublished()
    {
        var (output, _) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(Gate("One", "name: \"One\", number: 9")));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Gates|One|9"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnOptionRestrictedToItsCompilationIsStillPublished()
    {
        var (output, _) = RealGeneratorHelper.Run(
            DeclaredIdsKit.Generator(),
            Source(Gate("One", "7, \"One\"", ", RestrictToCurrentCompilation = true")));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Gates|One|7"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void ACollectionOfAnotherAssemblyIsNamedByTheOptionsOfThisOne()
    {
        var collections = RealGeneratorHelper.Compile(Source());
        var options = """
            using Fdw.Collections.Attributes;
            using Test;

            namespace Other;

            [TypeOption(typeof(Gates), "Far")]
            public sealed class FarGate : GateBase
            {
                public FarGate() : base(11, "Far") { }
            }
            """;

        var (asCompilation, _) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), options, [collections.ToMetadataReference()]);
        var (asImage, imageDiagnostics) = RealGeneratorHelper.Run(
            DeclaredIdsKit.Generator(),
            options,
            [MetadataReference.CreateFromImage(CompilationHelper.CreateAssemblyImage(collections))]);

        DeclaredIdsKit.Published(asCompilation).ShouldBe(["Test.Gates|Far|11"]);
        DeclaredIdsKit.Published(asImage).ShouldBe(["Test.Gates|Far|11"]);
        imageDiagnostics.Where(DeclaredIdsKit.Failed).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnIdComputedAtRunTimeIsPublishedAsANameWithNoId()
    {
        var helper = """
            public static class Computed
            {
                public static int Number() => 3;
            }
            """;

        var (output, diagnostics) = RealGeneratorHelper.Run(
            DeclaredIdsKit.Generator(),
            Source(helper, Gate("One", "Computed.Number(), \"One\"")));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Gates|One|"]);
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnIdDerivedFromTheTypeNameIsPublishedAsANameWithNoId()
    {
        var derived = """
            public abstract class DerivedBase : TypeOptionBase<DerivedBase>
            {
                protected DerivedBase(string name) : base(name) { }
            }

            [TypeCollection(typeof(DerivedBase), typeof(DerivedBase), typeof(Derivations))]
            public partial class Derivations : TypeCollectionBase<DerivedBase, DerivedBase>
            {
            }

            [TypeOption(typeof(Derivations), "Plain")]
            public sealed class PlainDerivation : DerivedBase
            {
                public PlainDerivation() : base("Plain") { }
            }
            """;

        var (output, diagnostics) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(derived));

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Derivations|Plain|"]);
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnIdPassedToABaseOfAnotherAssemblyThatMarksNoParameterIsPublishedAsANameWithNoId()
    {
        var baseOfOther = Header + """


            public abstract class OtherBase : TypeOptionBase<int, OtherBase>
            {
                protected OtherBase(int id, string name) : base(id, name) { }
            }

            [TypeCollection(typeof(OtherBase), typeof(OtherBase), typeof(Others))]
            public partial class Others : TypeCollectionBase<OtherBase, OtherBase>
            {
            }
            """;
        var options = Header + """


            [TypeOption(typeof(Others), "Far")]
            public sealed class FarOther : OtherBase
            {
                public FarOther() : base(5, "Far") { }
            }
            """;
        var image = MetadataReference.CreateFromImage(CompilationHelper.CreateAssemblyImage(RealGeneratorHelper.Compile(baseOfOther)));

        var (output, diagnostics) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), options, [image]);

        DeclaredIdsKit.Published(output).ShouldBe(["Test.Others|Far|"]);
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("TypeCollection")]
    [InlineData("MutableTypeCollection")]
    [InlineData("TypeInstanceCollection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnUnreadableIdIsReportedOnceByTheCollectionGeneratorAndNotAgainByThisOne(string kind)
    {
        var helper = """
            public static class Computed
            {
                public static int Number() => 3;
            }
            """;
        var source = Source(helper, Gate("One", "Computed.Number(), \"One\"")).Replace("[TypeCollection(", $"[{kind}(", StringComparison.Ordinal);

        var (_, alone) = RealGeneratorHelper.Run(CollectionGenerator(kind), source);
        var (_, together) = RealGeneratorHelper.Run([CollectionGenerator(kind), DeclaredIdsKit.Generator()], source);
        var (_, thisOne) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), source);

        alone.Count(diagnostic => string.Equals(diagnostic.Id, "TC013", StringComparison.Ordinal)).ShouldBe(1);
        together.Select(diagnostic => diagnostic.ToString()).Order(StringComparer.Ordinal)
            .ShouldBe(alone.Select(diagnostic => diagnostic.ToString()).Order(StringComparer.Ordinal));
        thisOne.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void TheAttributesAreSortedByCollectionThenNameWhateverTheOrderOfTheDeclarations()
    {
        var bolts = """
            [TypeCollection(typeof(GateBase), typeof(GateBase), typeof(Bolts))]
            public partial class Bolts : TypeCollectionBase<GateBase, GateBase>
            {
            }
            """;
        var zeta = Gate("Zeta", "5, \"Zeta\"");
        var alpha = Gate("Alpha", "1, \"Alpha\"");
        var mid = Gate("Mid", "2, \"Mid\"").Replace("typeof(Gates)", "typeof(Bolts)", StringComparison.Ordinal);

        var (forward, _) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(bolts, zeta, alpha, mid));
        var (backward, _) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(bolts, mid, alpha, zeta));

        string[] expected = ["Test.Bolts|Mid|2", "Test.Gates|Alpha|1", "Test.Gates|Zeta|5"];
        DeclaredIdsKit.Published(forward).ShouldBe(expected);
        DeclaredIdsKit.Published(backward).ShouldBe(expected);
        DeclaredIdsKit.GeneratedText(backward).ShouldBe(DeclaredIdsKit.GeneratedText(forward));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnUnrelatedChangeOfTheCompilationIsServedFromTheIncrementalCache()
    {
        var compilation = RealGeneratorHelper.Compile(Source(Gate("One", "7, \"One\""), Gate("Two", "8, \"Two\"")));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [DeclaredIdsKit.Generator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        driver = driver.RunGenerators(
            compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Unrelated { public sealed class Quiet { } }", cancellationToken: TestContext.Current.CancellationToken)),
            TestContext.Current.CancellationToken);

        var result = driver.GetRunResult().Results.Single();
        result.Exception.ShouldBeNull();
        result.TrackedSteps.ShouldContainKey("DeclaredTypeOptionIds");
        result.TrackedSteps["DeclaredTypeOptionIds"].SelectMany(step => step.Outputs).ShouldAllBe(output => output.Reason == IncrementalStepRunReason.Unchanged);
        result.TrackedOutputSteps.SelectMany(steps => steps.Value).SelectMany(step => step.Outputs)
            .ShouldAllBe(output => output.Reason == IncrementalStepRunReason.Cached || output.Reason == IncrementalStepRunReason.Unchanged);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AGenericCollectionPublishesNothing()
    {
        var boxes = """
            public abstract class BoxBase<T> : TypeOptionBase<int, BoxBase<T>>
            {
                protected BoxBase([TypeOptionId] int number, string name) : base(number, name) { }
            }

            [TypeCollection(typeof(BoxBase<int>), typeof(BoxBase<int>), typeof(Boxes<int>))]
            public partial class Boxes<T> : TypeCollectionBase<BoxBase<int>, BoxBase<int>>
            {
            }

            [TypeOption(typeof(Boxes<int>), "Whole")]
            public sealed class WholeBox : BoxBase<int>
            {
                public WholeBox() : base(4, "Whole") { }
            }
            """;

        var (output, diagnostics) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source(boxes));

        DeclaredIdsKit.Published(output).ShouldBeEmpty();
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnAssemblyWithNoOptionsEmitsNothingAndSaysNothing()
    {
        var (output, diagnostics) = RealGeneratorHelper.Run(DeclaredIdsKit.Generator(), Source());

        DeclaredIdsKit.FilesEmitted(output).ShouldBe(0);
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void OptionsWithNoAttributeTypeToPublishThemWithGiveTC015AndNoFile()
    {
        var oldCollections = """
            namespace Fdw.Collections.Attributes
            {
                [System.AttributeUsage(System.AttributeTargets.Class)]
                public sealed class TypeOptionAttribute : System.Attribute
                {
                    public TypeOptionAttribute(System.Type collectionType, string name) { }
                }
            }
            """;
        var options = """
            using Fdw.Collections.Attributes;

            namespace Old;

            public sealed class Items { }

            [TypeOption(typeof(Items), "One")]
            public sealed class OneOption { }
            """;
        var runtime = RuntimeReferences();
        var oldAssembly = CSharpCompilation.Create(
            "Fdw.Collections",
            [CSharpSyntaxTree.ParseText(oldCollections, cancellationToken: TestContext.Current.CancellationToken)],
            runtime,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var compilation = CSharpCompilation.Create(
            "Old" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(options, cancellationToken: TestContext.Current.CancellationToken)],
            [.. runtime, MetadataReference.CreateFromImage(CompilationHelper.CreateAssemblyImage(oldAssembly))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        CSharpGeneratorDriver.Create(DeclaredIdsKit.Generator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        var tc015 = diagnostics.Single(diagnostic => string.Equals(diagnostic.Id, "TC015", StringComparison.Ordinal));
        tc015.Severity.ShouldBe(DiagnosticSeverity.Warning);
        tc015.GetMessage().ShouldContain("DeclaredTypeOptionIdAttribute");
        DeclaredIdsKit.FilesEmitted(output).ShouldBe(0);
    }

    [Theory]
    [InlineData("TypeCollection")]
    [InlineData("MutableTypeCollection")]
    [InlineData("TypeInstanceCollection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void TheCollectionGeneratorsWriteTheSameTextWithThisGeneratorAddedAsWithoutIt(string kind)
    {
        var source = Source(Gate("One", "7, \"One\""), Gate("Two", "8, \"Two\"")).Replace("[TypeCollection(", $"[{kind}(", StringComparison.Ordinal);

        var (alone, aloneDiagnostics) = RealGeneratorHelper.Run(CollectionGenerator(kind), source);
        var (together, togetherDiagnostics) = RealGeneratorHelper.Run([CollectionGenerator(kind), DeclaredIdsKit.Generator()], source);

        DeclaredIdsKit.TextOfOtherGenerators(together).ShouldBe(DeclaredIdsKit.GeneratedText(alone));
        DeclaredIdsKit.TextOfOtherGenerators(alone).ShouldNotBeEmpty();
        DeclaredIdsKit.Published(together).ShouldBe(["Test.Gates|One|7", "Test.Gates|Two|8"]);
        togetherDiagnostics.Select(diagnostic => diagnostic.ToString()).ShouldBe(aloneDiagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    private static IIncrementalGenerator CollectionGenerator(string kind) => kind switch
    {
        "TypeCollection" => new TypeCollectionGenerator(),
        "MutableTypeCollection" => new MutableTypeCollectionGenerator(),
        _ => new TypeInstanceCollectionGenerator(),
    };

    private static List<MetadataReference> RuntimeReferences()
    {
        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string
            ?? throw new InvalidOperationException("The test host lists no TRUSTED_PLATFORM_ASSEMBLIES.");

        return
        [
            .. trusted
                .Split(Path.PathSeparator)
                .Where(path => Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal)
                    || string.Equals(Path.GetFileName(path), "netstandard.dll", StringComparison.Ordinal)
                    || string.Equals(Path.GetFileName(path), "mscorlib.dll", StringComparison.Ordinal))
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
        ];
    }

    private static string Source(params string[] parts) => string.Join("\n\n", new[] { Header, GateBase }.Concat(parts));

    private static string Gate(string name, string baseArguments, string attributeArguments = "") => $$"""
        [TypeOption(typeof(Gates), "{{name}}"{{attributeArguments}})]
        public sealed class {{name}}Gate : GateBase
        {
            public {{name}}Gate() : base({{baseArguments}}) { }
        }
        """;
}
