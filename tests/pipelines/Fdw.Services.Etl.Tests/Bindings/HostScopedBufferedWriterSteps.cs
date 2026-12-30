using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Buffering;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of HostScopedBufferedWriter.feature (FDW-9639): the generated <see cref="BufferedFlowReporter"/> registered in the Host scope over a scoped
/// reporter, called, and drained by the host's stop.
/// </summary>
[Binding]
internal sealed class HostScopedBufferedWriterSteps : IDisposable
{
    private readonly ServiceCollection _services = new();
    private ServiceProvider? _host;

    [Given("the flow reporter is registered as a Host-scoped writer whose full queue waits")]
    public void TheReporterIsRegistered()
    {
        _services.AddSingleton<ScopedStarts>();
        _services.AddScoped<ScopedStartReporter>();
        BufferedFlowReporter.Register(
            _services, BufferScopes.Host, new BufferedWriterOptions(FullQueueRules.Wait, 10, TimeSpan.FromSeconds(5)), provider => provider.GetRequiredService<ScopedStartReporter>());
        _host = _services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [When("the steps {string} start through the host's writer")]
    public async Task TheStepsStart(string steps)
    {
        var reporter = Host.GetRequiredService<IFlowReporter>();
        foreach (var step in List(steps))
        {
            await reporter.StepStarting(Guid.CreateVersion7(), step, null, TestContext.Current.CancellationToken);
        }
    }

    [When("a caller signed in as {string} first resolves the host's writer and starts the step {string} through it")]
    public async Task ACallerResolvesTheWriter(string user, string step)
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(context => context.UserId).Returns(user);
        accessor.Current = caller.Object;
        try
        {
            await Host.GetRequiredService<IFlowReporter>().StepStarting(Guid.CreateVersion7(), step, null, TestContext.Current.CancellationToken);
        }
        finally
        {
            accessor.Current = null;
        }
    }

    [When("the host stops")]
    public Task TheHostStops()
        => Assert.Single(Host.GetServices<IHostedService>().OfType<BufferedHostDrain>()).StopAsync(TestContext.Current.CancellationToken);

    [Then("the starts were written in the order {string}")]
    public void TheStartsWereWrittenInOrder(string steps) => Assert.Equal(List(steps), Starts.Written.Select(written => written.Step));

    [Then("each start was written in a scope of its own")]
    public void EachStartHadItsOwnScope() => Assert.Equal(Starts.Written.Count, Starts.Written.Select(written => written.Reporter).Distinct().Count());

    [Then("every scope a start was written in was disposed")]
    public void EveryScopeWasDisposed() => Assert.All(Starts.Written, written => Assert.Contains(written.Reporter, Starts.Disposed));

    [Then("the start was written under no caller's authentication context")]
    public void WrittenUnderNoCaller() => Assert.Null(Assert.Single(Starts.WrittenAs));

    [Then("the host's writer holds nothing unwritten")]
    public void NothingUnwritten() => Assert.Equal(0, Assert.IsAssignableFrom<IBufferedWriter>(Host.GetRequiredService<IFlowReporter>()).Unwritten);

    /// <inheritdoc />
    public void Dispose() => _host?.Dispose();

    private ServiceProvider Host => Assert.IsType<ServiceProvider>(_host);

    private ScopedStarts Starts => Host.GetRequiredService<ScopedStarts>();

    private static string[] List(string values) => values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
