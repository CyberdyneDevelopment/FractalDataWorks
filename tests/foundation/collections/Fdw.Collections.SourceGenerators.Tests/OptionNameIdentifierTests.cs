using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// An option name that is not a C# identifier (FDW-9813): the generators use the name unchanged as the member they emit,
/// so such a name gets exactly one error that names the collection, the option and the name, and nothing is emitted for it.
/// </summary>
/// <remarks>
/// RST 02c1b42b named an AuthorizationTargetKinds option "orchestration-node"; TypeOptionExtensionGenerator wrote
/// AuthorizationTargetKinds.orchestration-nodeExtension.g.cs and the build failed with CS0246, CS0548, CS0501 and
/// CS0538 inside it, none naming the cause.
/// </remarks>
public class OptionNameIdentifierTests
{
    private const string HyphenatedName = "orchestration-node";

    private const string TypeOptionUsings = """
        using System;
        using System.Collections.Generic;
        using Fdw.Collections;
        using Fdw.Collections.Attributes;

        namespace Test;

        """;

    private const string ServiceTypeUsings = """
        using System;
        using System.Collections.Generic;
        using Fdw.Abstractions;
        using Fdw.Collections;
        using Fdw.Configuration;
        using Fdw.ServiceTypes;

        namespace Test;

        public interface IWidgetService : IGenericService { }
        public interface IWidgetConfiguration : IGenericConfiguration { }
        public interface IWidgetFactory : IServiceFactory<IWidgetService, IWidgetConfiguration> { }
        public interface IWidgetType : IServiceType { }

        """;

    private static readonly Dictionary<string, Func<IIncrementalGenerator>> TypeOptionKinds = new(StringComparer.Ordinal)
    {
        ["TypeCollection"] = () => new TypeCollectionGenerator(),
        ["MutableTypeCollection"] = () => new MutableTypeCollectionGenerator(),
        ["TypeInstanceCollection"] = () => new TypeInstanceCollectionGenerator(),
    };

    private static readonly Dictionary<string, (string CollectionBase, Func<IIncrementalGenerator> Create)> ServiceTypeKinds = new(StringComparer.Ordinal)
    {
        ["ServiceTypeCollection"] = ("ServiceTypeCollectionBase", () => new ServiceTypeCollectionGenerator()),
        ["MutableServiceTypeCollection"] = ("MutableServiceTypeCollectionBase", () => new MutableServiceTypeCollectionGenerator()),
        ["ServiceTypeInstanceCollection"] = ("ServiceTypeCollectionBase", () => new ServiceTypeInstanceCollectionGenerator()),
    };

    /// <summary>The three TypeOption collection kinds, by attribute name.</summary>
    public static TheoryData<string> TypeOptionKindNames => new(TypeOptionKinds.Keys);

    /// <summary>The three ServiceType collection kinds, by attribute name.</summary>
    public static TheoryData<string> ServiceTypeKindNames => new(ServiceTypeKinds.Keys);

    /// <summary>
    /// The RST case: the collection is declared elsewhere, so TypeOptionExtensionGenerator is the only generator that sees
    /// the option. It reports TC016 once, on the option's declaration, and writes no extension.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void HyphenatedOptionNameReportsOneTc014AndEmitsNoExtension()
    {
        var (output, diagnostics, run) = RealGeneratorHelper.RunAll(
            [new TypeOptionExtensionGenerator()],
            TypeOptionSource("TypeCollection", HyphenatedName));

        var tc014 = diagnostics.Where(d => string.Equals(d.Id, "TC016", StringComparison.Ordinal)).ToList();
        tc014.Count.ShouldBe(1);
        tc014[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        tc014[0].Location.IsInSource.ShouldBeTrue("TC016 is reported on the option's own declaration");
        var message = tc014[0].GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("Test.Widgets");
        message.ShouldContain("Test.NamedWidget");
        message.ShouldContain(HyphenatedName);

        GeneratedHintNames(run).ShouldBeEmpty();
        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
    }

    /// <summary>
    /// The collection and the option in one compilation: the collection generator leaves the option out silently and
    /// TypeOptionExtensionGenerator reports it, so the author sees one TC016 and no error in generated code.
    /// </summary>
    [Theory]
    [MemberData(nameof(TypeOptionKindNames))]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void HyphenatedOptionNameIsReportedOnceAndLeftOutOfTheCollection(string kind)
    {
        var (output, diagnostics, run) = RealGeneratorHelper.RunAll(
            [TypeOptionKinds[kind](), new TypeOptionExtensionGenerator()],
            TypeOptionSource(kind, HyphenatedName));

        diagnostics.Count(d => string.Equals(d.Id, "TC016", StringComparison.Ordinal)).ShouldBe(1);
        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
        GeneratedTexts(run).ShouldNotContain(text => text.Contains(HyphenatedName, StringComparison.Ordinal));
    }

    /// <summary>
    /// A ServiceType Implementation is not seen by TypeOptionExtensionGenerator, so its collection generator reports ST007
    /// itself, once, and leaves it out.
    /// </summary>
    [Theory]
    [MemberData(nameof(ServiceTypeKindNames))]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void HyphenatedImplementationNameReportsOneSt007AndIsLeftOutOfTheCollection(string kind)
    {
        var (collectionBase, create) = ServiceTypeKinds[kind];

        var (output, diagnostics, run) = RealGeneratorHelper.RunAll([create()], ServiceTypeSource(kind, collectionBase, HyphenatedName));

        var st007 = diagnostics.Where(d => string.Equals(d.Id, "ST007", StringComparison.Ordinal)).ToList();
        st007.Count.ShouldBe(1);
        st007[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        var message = st007[0].GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("WidgetTypes");
        message.ShouldContain("Test.NamedWidgetType");
        message.ShouldContain(HyphenatedName);

        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
        GeneratedTexts(run).ShouldNotContain(text => text.Contains(HyphenatedName, StringComparison.Ordinal));
    }

    /// <summary>
    /// The rule is C#'s own identifier rule, not only the hyphen: a space, a leading digit and a reserved keyword are
    /// refused the same way.
    /// </summary>
    [Theory]
    [InlineData("by name")]
    [InlineData("2fa")]
    [InlineData("class")]
    [InlineData("kind.node")]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void NameThatIsNotAnIdentifierReportsOneTc014(string optionName)
    {
        var (_, diagnostics, run) = RealGeneratorHelper.RunAll(
            [new TypeOptionExtensionGenerator()],
            TypeOptionSource("TypeCollection", optionName));

        diagnostics.Count(d => string.Equals(d.Id, "TC016", StringComparison.Ordinal)).ShouldBe(1);
        GeneratedHintNames(run).ShouldBeEmpty();
    }

    /// <summary>
    /// The guard stays narrow: the names options already use are identifiers and are not reported, and the extension is
    /// written and compiles. "orchestration_node" is the name the RST option is renamed to.
    /// </summary>
    [Theory]
    [InlineData("orchestration_node")]
    [InlineData("authorization_details")]
    [InlineData("tenant")]
    [InlineData("Open")]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void IdentifierNameIsNotReportedAndGetsAnExtension(string optionName)
    {
        var (output, diagnostics, run) = RealGeneratorHelper.RunAll(
            [new TypeCollectionGenerator(), new TypeOptionExtensionGenerator()],
            TypeOptionSource("TypeCollection", optionName));

        diagnostics.ShouldNotContain(d => string.Equals(d.Id, "TC016", StringComparison.Ordinal));
        GeneratedHintNames(run).ShouldContain($"Widgets.{optionName}Extension.g.cs");
        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
    }

    private static string TypeOptionSource(string collectionAttribute, string optionName) => TypeOptionUsings + $$"""
        public abstract class WidgetBase : TypeOptionBase<int, WidgetBase>
        {
            protected WidgetBase(int id, string name) : base(id, name) { }
        }

        [{{collectionAttribute}}(typeof(WidgetBase), typeof(WidgetBase), typeof(Widgets))]
        public partial class Widgets : TypeCollectionBase<WidgetBase, WidgetBase>
        {
        }

        [TypeOption(typeof(Widgets), "{{optionName}}")]
        public sealed class NamedWidget : WidgetBase
        {
            public NamedWidget() : base(1, "{{optionName}}") { }
        }
        """;

    private static string ServiceTypeSource(string collectionAttribute, string collectionBase, string optionName) => ServiceTypeUsings + $$"""
        public abstract class WidgetTypeBase
            : ServiceTypeBase<IWidgetService, IWidgetFactory, IWidgetConfiguration>, IWidgetType
        {
            protected WidgetTypeBase(string name) : base(name, "Widgets", name, name) { }
        }

        [{{collectionAttribute}}(typeof(WidgetTypeBase), typeof(IWidgetType), typeof(WidgetTypes))]
        public partial class WidgetTypes : {{collectionBase}}<WidgetTypeBase, IWidgetType>
        {
        }

        [Implementation(typeof(WidgetTypes), "{{optionName}}")]
        public sealed class NamedWidgetType : WidgetTypeBase
        {
            public NamedWidgetType() : base("{{optionName}}") { }
        }
        """;

    private static List<string> GeneratedHintNames(GeneratorDriverRunResult run) =>
        run.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName).ToList();

    private static List<string> GeneratedTexts(GeneratorDriverRunResult run) =>
        run.Results.SelectMany(r => r.GeneratedSources).Select(s => s.SourceText.ToString()).ToList();
}
