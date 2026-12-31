using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// A collection whose base or interface type cannot be found is reported, not generated without its members (FDW-3499).
/// </summary>
public class CollectionTypeResolutionTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnUnboundBaseThatCannotBeClosedReportsTc018()
    {
        // The collection derives from no TypeCollectionBase, so nothing closes WidgetBase<>.
        const string source = """
            using Fdw.Collections;
            using Fdw.Collections.Attributes;

            namespace Test;

            public interface IWidget { }

            public abstract class WidgetBase<T> : TypeOptionBase<int, WidgetBase<T>>, IWidget
            {
                protected WidgetBase(int id, string name) : base(id, name) { }
            }

            [TypeCollection(typeof(WidgetBase<>), typeof(IWidget), typeof(Widgets))]
            public partial class Widgets
            {
            }
            """;

        var (_, diagnostics) = RealGeneratorHelper.Run(new TypeCollectionGenerator(), source);

        var tc018 = diagnostics.Where(d => string.Equals(d.Id, "TC018", StringComparison.Ordinal)).ToList();
        tc018.Count.ShouldBe(1);
        tc018[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        tc018[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("Test.WidgetBase<>");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void ANestedBaseTypeIsFoundAndItsAbstractMembersAreImplemented()
    {
        const string source = """
            using Fdw.Collections;
            using Fdw.Collections.Attributes;

            namespace Test;

            public static class Holder
            {
                public abstract class WidgetBase : TypeOptionBase<int, WidgetBase>
                {
                    protected WidgetBase(int id, string name) : base(id, name) { }

                    public abstract int Size();
                }
            }

            [TypeCollection(typeof(Holder.WidgetBase), typeof(Holder.WidgetBase), typeof(Widgets))]
            public partial class Widgets : TypeCollectionBase<Holder.WidgetBase, Holder.WidgetBase>
            {
            }
            """;

        var (output, diagnostics) = RealGeneratorHelper.Run(new TypeCollectionGenerator(), source);

        diagnostics.ShouldNotContain(d => string.Equals(d.Id, "TC018", StringComparison.Ordinal));
        RealGeneratorHelper.Errors(output).ShouldBeEmpty();
    }
}
