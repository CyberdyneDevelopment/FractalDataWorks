using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW089 and FDW090 (FDW-11127): an asynchronous method takes a CancellationToken, and one it takes is used where the body does asynchronous work.
/// </summary>
public class CancellationTokenAnalyzerTests
{
    // The types the rules read by their full names. Appended after each snippet, which opens with its usings (CS1529).
    private const string Stubs = @"
namespace Microsoft.AspNetCore.Http { public abstract class HttpContext { } }
namespace Microsoft.AspNetCore.SignalR { public abstract class Hub { } }
namespace Microsoft.AspNetCore.Components { public abstract class ComponentBase { } }
namespace Fdw.Abstractions
{
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public sealed class RunsToCompletionAttribute : System.Attribute
    {
        public RunsToCompletionAttribute(string reason) { Reason = reason; }

        public string Reason { get; }
    }

    [System.AttributeUsage(System.AttributeTargets.Interface)]
    public sealed class HubClientContractAttribute : System.Attribute { }
}
namespace Xunit.v3 { public interface IFactAttribute { } }
namespace Xunit
{
    public sealed class FactAttribute : System.Attribute, Xunit.v3.IFactAttribute { }

    public interface ITestContext { System.Threading.CancellationToken CancellationToken { get; } }

    public sealed class TestContext : ITestContext
    {
        public static ITestContext Current => new TestContext();

        public System.Threading.CancellationToken CancellationToken => default;
    }
}
namespace Reqnroll
{
    public abstract class StepDefinitionBaseAttribute : System.Attribute { }

    public sealed class WhenAttribute : StepDefinitionBaseAttribute { }

    public abstract class HookAttribute : System.Attribute { }

    public sealed class BeforeScenarioAttribute : HookAttribute { }
}
";

    private static Task Run(string source)
    {
        var test = new CSharpAnalyzerTest<CancellationTokenAnalyzer, DefaultVerifier>
        {
            TestCode = source + Stubs,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net90,
        };
        return test.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public void BothRulesShipDisabledAsErrors() =>
        Assert.All(new CancellationTokenAnalyzer().SupportedDiagnostics, rule =>
        {
            Assert.False(rule.IsEnabledByDefault);
            Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, rule.DefaultSeverity);
        });

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AMethodThatReturnsATaskWithoutATokenIsRefused() => Run(@"
using System.Collections.Generic;
using System.Threading.Tasks;

interface IStore
{
    Task {|FDW089:Save|}();
    Task<int> {|FDW089:Count|}();
    ValueTask {|FDW089:Flush|}();
    ValueTask<int> {|FDW089:Next|}();
    IAsyncEnumerable<int> {|FDW089:Rows|}();
}

class Store
{
    private async void {|FDW089:Fire|}() => await Task.Yield();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task AMethodWithATokenOrNothingAsynchronousPasses() => Run(@"
using System.Threading;
using System.Threading.Tasks;

interface IStore
{
    Task Save(CancellationToken cancellationToken = default);
    Task Keep(CancellationToken? cancellationToken);
    int Count();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ASignatureSetElsewherePasses() => Run(@"
using System;
using System.Threading.Tasks;

abstract class Base
{
    public abstract Task {|FDW089:Run|}();
}

class Derived : Base, IAsyncDisposable
{
    public override Task Run() => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static Task Main(string[] args) => Task.CompletedTask;
}

class Explicit : IAsyncDisposable
{
    ValueTask IAsyncDisposable.DisposeAsync() => ValueTask.CompletedTask;
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task WebHubAndComponentShapesPass() => Run(@"
using System;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;

class Middleware
{
    public Task Invoke(HttpContext context) => Task.CompletedTask;
}

class StatusHub : Hub
{
    public Task Subscribe(string name) => Task.CompletedTask;
}

[HubClientContract]
interface IStatusClient
{
    Task Changed(string name);
}

class Page : ComponentBase
{
    private Task Refresh() => Task.CompletedTask;

    private Task Clicked(EventArgs args) => Task.CompletedTask;

    private Task {|FDW089:Load|}(string name) => Task.Delay(1);
}

class Local
{
    public void Start()
    {
        Task Step() => Task.CompletedTask;
        Func<Task> run = () => Step();
    }
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task WorkThatRunsToCompletionPassesWithItsReason() => Run(@"
using System.Threading.Tasks;
using Fdw.Abstractions;

class Audit
{
    [RunsToCompletion(""The change is committed."")]
    public async Task Record() => await Task.Yield();

    [RunsToCompletion("" "")]
    public async Task {|FDW089:Settle|}() => await Task.Yield();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATokenThatAsynchronousWorkNeverReadsIsRefused() => Run(@"
using System.Threading;
using System.Threading.Tasks;

class Store
{
    public async Task Save(CancellationToken {|FDW090:cancellationToken|}) => await Task.Delay(1);

    public Task Keep(CancellationToken {|FDW090:cancellationToken|}) => Task.Delay(1);

    public async Task Drop(CancellationToken {|FDW090:cancellationToken|})
    {
        await Task.Yield();
    }
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATokenOfWorkThatStatesWhyItRunsToCompletionNeedNotBeRead() => Run(@"
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;

class Reporter
{
    [RunsToCompletion(""The record says the step was cancelled."")]
    public Task StepCancelled(CancellationToken cancellationToken) => Task.Delay(1);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATokenThatIsUsedPasses() => Run(@"
using System.Threading;
using System.Threading.Tasks;

class Store
{
    public Task Save(CancellationToken cancellationToken) => Task.Delay(1, cancellationToken);

    public Task Keep(Task work, CancellationToken cancellationToken) => work.WaitAsync(cancellationToken);

    public async Task Drop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
    }
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATokenWithNothingToCancelPasses() => Run(@"
using System.Threading;
using System.Threading.Tasks;

class Store
{
    public Task Save(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> Count(CancellationToken cancellationToken) => Task.FromResult(1);

    public ValueTask<int> Next(CancellationToken cancellationToken) => ValueTask.FromResult(1);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task WorkThatOnlyAnswersACompletedTaskPasses() => Run(@"
using System.Threading;
using System.Threading.Tasks;

class Handler
{
    protected static Task<int> Ran() => Task.FromResult(1);

    private static Task Done()
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnInitialized() => Task.CompletedTask;

    private int _calls;

    private Task<int> Counted(bool again)
    {
        _calls++;
        return again ? Task.FromResult(_calls) : Task.FromResult(0);
    }

    public Task<int> Tally(CancellationToken cancellationToken) => Counted(true);

    public Task<System.Func<Task>> Later(CancellationToken cancellationToken) => Task.FromResult<System.Func<Task>>(() => Task.Delay(1));

    public Task<int> Print(CancellationToken cancellationToken) => Ran();

    public Task Close(CancellationToken cancellationToken)
    {
        return Done();
    }
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ACallThatMayDoWorkStillNeedsTheTokenRead() => Run(@"
using System.Threading;
using System.Threading.Tasks;

class Handler
{
    protected virtual Task Hook() => Task.CompletedTask;

    private static Task {|FDW089:Wait|}() => Task.Delay(1);

    public Task First(CancellationToken {|FDW090:cancellationToken|}) => Hook();

    public Task Second(CancellationToken {|FDW090:cancellationToken|}) => Wait();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATestOrStepThatReadsTheTestContextTokenPasses() => Run(@"
using System.Threading.Tasks;
using Reqnroll;
using Xunit;

class Scenarios
{
    [Fact]
    public async Task Saves() => await Task.Delay(1, TestContext.Current.CancellationToken);

    [When]
    public Task Saved() => Task.Delay(1, TestContext.Current.CancellationToken);

    [BeforeScenario]
    public async Task Open() => await Task.Delay(1, TestContext.Current.CancellationToken);
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATestOrStepThatDoesNotReadTheTestContextTokenIsRefused() => Run(@"
using System.Threading.Tasks;
using Reqnroll;
using Xunit;

class Scenarios
{
    [Fact]
    public async Task {|FDW089:Saves|}() => await Task.Yield();

    [When]
    public Task {|FDW089:Saved|}() => Task.Delay(1);

    [BeforeScenario]
    public async Task {|FDW089:Open|}() => await Task.Yield();
}
");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public Task ATestOrStepWithNothingAsynchronousPassesWithoutTheToken() => Run(@"
using System.Threading.Tasks;
using Reqnroll;
using Xunit;

class Scenarios
{
    [Fact]
    public Task Saves() => Task.CompletedTask;

    [When]
    public Task Saved() => Task.CompletedTask;
}
");
}
