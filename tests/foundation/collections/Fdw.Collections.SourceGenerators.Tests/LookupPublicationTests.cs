using System;
using System.Linq;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// The lookups a generated collection builds on first use are published guard last, through Volatile (FDW-9830).
/// </summary>
/// <remarks>
/// A generated collection builds its lookup dictionaries on first use, under a lock, but checks <c>_all</c> without the lock: a thread that finds <c>_all</c> set
/// goes on to read <c>_byName</c> and <c>_byId</c>. ServiceTypeCollectionGenerator used to assign <c>_all</c> first, so a second thread arriving while the
/// first was still building <c>_byName</c> read it as null: the NullReferenceException in <c>PolicyTypes.ByName</c> that failed a test of Fdw.Services.Etl.Tests
/// (fdw-test of df1045f322) in one run of 21,504. A race of that size cannot be asked of a generator test, so this asks what the race needs: the guard is read by
/// Volatile.Read, never assigned plainly, and published by Volatile.Write as the last statement of the method, so every other lookup is built before it. The sources
/// declare no option, so the generated method builds no lookup dictionary: the test does not depend on which lookups a collection has, and holds for the ones it has.
/// </remarks>
public class LookupPublicationTests
{
    private const string ServiceTypeSource = """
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

        public abstract class WidgetTypeBase
            : ServiceTypeBase<IWidgetService, IWidgetFactory, IWidgetConfiguration>, IWidgetType
        {
            protected WidgetTypeBase(string name) : base(name, "Widgets", name, name) { }
        }

        [ServiceTypeCollection(typeof(WidgetTypeBase), typeof(IWidgetType), typeof(WidgetTypes))]
        public partial class WidgetTypes : ServiceTypeCollectionBase<WidgetTypeBase, IWidgetType>
        {
        }
        """;

    private const string TypeOptionSource = """
        using System;
        using System.Collections.Generic;
        using Fdw.Collections;
        using Fdw.Collections.Attributes;

        namespace Test;

        public abstract class WidgetBase : TypeOptionBase<int, WidgetBase>
        {
            protected WidgetBase(int id, string name) : base(id, name) { }
        }

        [TypeCollection(typeof(WidgetBase), typeof(WidgetBase), typeof(Widgets))]
        public partial class Widgets : TypeCollectionBase<WidgetBase, WidgetBase>
        {
        }
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AServiceTypeCollectionPublishesItsGuardLast()
    {
        AssertGuardIsPublishedLast(Generated(new ServiceTypeCollectionGenerator(), ServiceTypeSource, "private static void EnsureLookups()"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void ATypeCollectionPublishesItsGuardLast()
    {
        AssertGuardIsPublishedLast(Generated(new TypeCollectionGenerator(), TypeOptionSource, "private static void EnsureFrozen()"));
    }

    private static void AssertGuardIsPublishedLast(string method)
    {
        var beforeLock = method[..method.IndexOf("lock (", System.StringComparison.Ordinal)];
        beforeLock.ShouldContain("Volatile.Read(ref _all)");
        method.Contains("_all = ", System.StringComparison.Ordinal).ShouldBeFalse("a plain assignment of _all is the unordered publication this test exists to refuse");

        var guard = method.IndexOf("Volatile.Write(ref _all, ", System.StringComparison.Ordinal);
        guard.ShouldBeGreaterThan(-1, "_all is published through Volatile.Write");

        // Nothing after the publishing statement but the closing braces of the lock and of the method: no lookup is assigned after the guard.
        var statementEnd = method.AsSpan(guard).IndexOf('\n');
        var after = statementEnd < 0 ? string.Empty : method[(guard + statementEnd)..];
        after.Where(character => !char.IsWhiteSpace(character) && character != '}').ShouldBeEmpty("only closing braces follow the statement that publishes _all");
    }

    /// <summary>The text of the generated method that declares <paramref name="signature"/>: from its signature to its closing brace, which stands at the method's own indent.</summary>
    private static string Generated(Microsoft.CodeAnalysis.IIncrementalGenerator generator, string source, string signature)
    {
        var (output, _) = RealGeneratorHelper.Run(generator, source);
        var text = output.SyntaxTrees
            .Select(tree => tree.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal))
            .FirstOrDefault(code => code.Contains(signature, System.StringComparison.Ordinal))
            .ShouldNotBeNull($"the generator wrote no method {signature}");
        var rest = text[text.IndexOf(signature, System.StringComparison.Ordinal)..];
        return rest[..(rest.IndexOf("\n        }\n", System.StringComparison.Ordinal) + 1)];
    }
}
