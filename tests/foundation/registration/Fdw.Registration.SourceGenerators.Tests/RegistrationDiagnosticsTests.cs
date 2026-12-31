using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;

namespace Fdw.Registration.SourceGenerators.Tests;

/// <summary>
/// An option the module initializer cannot register is reported, not left out silently (FDW-3499).
/// </summary>
public class RegistrationDiagnosticsTests
{
    private const string ConsumerSource = @"
namespace Consumer;

public class Program
{
    public static void Main() { }
}
";

    private const string CollectionSource = @"
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Library;

public abstract class ConnectionBase : TypeOptionBase<int, ConnectionBase>
{
    protected ConnectionBase(int id, string name) : base(id, name) { }
}

[TypeCollection(typeof(ConnectionBase), typeof(ConnectionBase), typeof(Connections))]
public abstract partial class Connections : TypeCollectionBase<ConnectionBase, ConnectionBase> { }
";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void AnOptionWithoutAPublicParameterlessConstructorReportsFdwrg001()
    {
        var library = CollectionSource + @"
[TypeOption(typeof(Connections), ""Stated"")]
public sealed class StatedConnection : ConnectionBase
{
    public StatedConnection(int id) : base(id, ""Stated"") { }
}
";

        var (_, diagnostics) = CompilationHelper.RunTypeOptionGenerator(ConsumerSource, [Reference(library)]);

        var reported = diagnostics.Where(d => string.Equals(d.Id, "FDWRG001", StringComparison.Ordinal)).ToList();
        reported.Count.ShouldBe(1);
        reported[0].Severity.ShouldBe(DiagnosticSeverity.Error);
        reported[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("Library.StatedConnection");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    public void AnOptionRestrictedToItsOwnCompilationReportsNothing()
    {
        var library = CollectionSource + @"
[TypeOption(typeof(Connections), ""Stated"", RestrictToCurrentCompilation = true)]
public sealed class StatedConnection : ConnectionBase
{
    public StatedConnection(int id) : base(id, ""Stated"") { }
}
";

        var (_, diagnostics) = CompilationHelper.RunTypeOptionGenerator(ConsumerSource, [Reference(library)]);

        diagnostics.ShouldNotContain(d => string.Equals(d.Id, "FDWRG001", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void TwoReplacementsOfOneTypeReportFdwrg002()
    {
        var library = CollectionSource + @"
[TypeOption(typeof(Connections), ""Original"")]
public class OriginalConnection : ConnectionBase
{
    public OriginalConnection() : base(1, ""Original"") { }
}

[Replaces(typeof(OriginalConnection))]
public sealed class FirstReplacement : OriginalConnection { }

[Replaces(typeof(OriginalConnection))]
public sealed class SecondReplacement : OriginalConnection { }
";

        var (_, diagnostics) = CompilationHelper.RunTypeOptionGenerator(ConsumerSource, [Reference(library)]);

        var reported = diagnostics.Where(d => string.Equals(d.Id, "FDWRG002", StringComparison.Ordinal)).ToList();
        reported.Count.ShouldBe(1);
        var message = reported[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        message.ShouldContain("Library.OriginalConnection");
        message.ShouldContain("Library.FirstReplacement");
        message.ShouldContain("Library.SecondReplacement");
    }

    private static PortableExecutableReference Reference(string librarySource) =>
        MetadataReference.CreateFromImage(
            CompilationHelper.CreateAssemblyImage(CompilationHelper.CreateCompilation(librarySource)));
}
