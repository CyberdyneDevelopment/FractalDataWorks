using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW084 and FDW085 (FDW-9639): a member of a [Buffered] interface that answers its caller is refused unless it is [Inline], and [Buffered] on an interface
/// that must stay inline is refused.
/// </summary>
public class BufferedInterfaceAnalyzerTests
{
    // The attributes the rules read, as Fdw.Services.Abstractions declares them. Appended after each snippet: a snippet opens with its usings, which must
    // precede every namespace in the file (CS1529).
    private const string Stubs = @"
namespace Fdw.Services.Buffering
{
    [System.AttributeUsage(System.AttributeTargets.Interface)]
    public sealed class BufferedAttribute : System.Attribute { }

    [System.AttributeUsage(System.AttributeTargets.Method | System.AttributeTargets.Property | System.AttributeTargets.Event)]
    public sealed class InlineAttribute : System.Attribute { }

    [System.AttributeUsage(System.AttributeTargets.Interface, AllowMultiple = true)]
    public sealed class MustStayInlineAttribute : System.Attribute
    {
        public MustStayInlineAttribute(string reason) { Reason = reason; }

        public string Reason { get; }
    }
}
";

    private static Task Run(string source)
    {
        var test = new CSharpAnalyzerTest<BufferedInterfaceAnalyzer, DefaultVerifier>
        {
            TestCode = source + Stubs,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net90,
        };
        return test.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AMemberThatReturnsNothingPasses() => Run(@"
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Buffering;

[Buffered]
interface IRecorder
{
    Task Started(string name, CancellationToken cancellationToken = default);
    ValueTask Ended(string name);
    void Noted(string name);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AMemberThatReturnsAValueIsRefused() => Run(@"
using System;
using System.Threading.Tasks;
using Fdw.Services.Buffering;

[Buffered]
interface IRecorder
{
    Task<Guid?> {|FDW084:Started|}(string name);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AMemberThatReturnsAValueMarkedInlinePasses() => Run(@"
using System;
using System.Threading.Tasks;
using Fdw.Services.Buffering;

[Buffered]
interface IRecorder
{
    [Inline]
    Task<Guid?> Started(string name);

    [Inline]
    int Count { get; }
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnOutParameterAPropertyAndAnEventAreRefused() => Run(@"
using System;
using Fdw.Services.Buffering;

[Buffered]
interface IRecorder
{
    void {|FDW084:Started|}(string name, out Guid id);
    int {|FDW084:Count|} { get; }
    event EventHandler {|FDW084:Changed|};
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnInheritedMemberThatReturnsAValueIsRefusedAtTheBufferedInterface() => Run(@"
using Fdw.Services.Buffering;

interface IReads
{
    int Count();
}

[Buffered]
interface {|FDW084:IRecorder|} : IReads
{
    void Noted(string name);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnInterfaceThatIsNotBufferedIsNotJudged() => Run(@"
using System.Threading.Tasks;

interface IReads
{
    Task<int> Count();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task BufferedOnAnInterfaceThatMustStayInlineIsRefused() => Run(@"
using Fdw.Services.Buffering;

[Buffered]
[MustStayInline(""the caller fails its change when the record cannot be kept"")]
interface {|FDW085:IAudit|}
{
    void Recorded(string change);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task BufferedOnAnInterfaceThatExtendsOneThatMustStayInlineIsRefused() => Run(@"
using Fdw.Services.Buffering;

[MustStayInline(""the next fire reads it"")]
interface IHistory
{
    void Fired(string schedule);
}

[Buffered]
interface {|FDW085:IQuickHistory|} : IHistory
{
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AnInterfaceThatMustStayInlineAndIsNotBufferedPasses() => Run(@"
using Fdw.Services.Buffering;

[MustStayInline(""the next fire reads it"")]
interface IHistory
{
    void Fired(string schedule);
}
");
}
