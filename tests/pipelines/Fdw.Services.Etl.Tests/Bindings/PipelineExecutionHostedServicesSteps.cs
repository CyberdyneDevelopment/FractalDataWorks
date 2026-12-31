using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineExecutionHostedServices.feature (FDW-3975, FDW-9704). Six hosted services ran since FDW-6986 (the recovery of at-once runs that lost their claim), seven
/// since FDW-9102 (the holder of the claim settings, registered first so it starts before the services that claim), eight since FDW-9091 (the stop grace) and nine since FDW-9502
/// (the ExecutionMonitor run sweep). Which of them a host registers is what its PipelineRuns row states, registered as the host's <see cref="IHostPipelineRuns"/>.
/// </summary>
[Binding]
internal sealed class PipelineExecutionHostedServicesSteps
{
    private const string HostName = "Fdw.Etl.Server";

    private readonly ServiceCollection _services = [];
    private Result? _registered;

    [Given("a host whose PipelineRuns row names the operational store {string} and says it takes up no queued runs")]
    public void AHostThatTakesUpNoQueuedRuns(string store) => TheRowStates(store, hostsQueuedRuns: false);

    [Then("the holder of the runs that start at once and the recovery of at-once runs are among the hosted services")]
    public void TheAtOnceServicesAreAmongThem()
    {
        Assert.Contains(Hosted(), descriptor => descriptor.ImplementationType == typeof(PipelineAtOnceRecoveryService));
        Assert.Contains(Hosted(), descriptor => descriptor.ImplementationType is null && descriptor.ImplementationFactory is not null);
    }

    [Then("the queue consumer, the components publisher, the wait monitor's loop, the escalation timer and the ExecutionMonitor run sweep are not")]
    public void TheQueuedServicesAreNot()
        => Assert.DoesNotContain(Hosted(), descriptor => descriptor.ImplementationType == typeof(PipelineExecutionBackgroundService)
            || descriptor.ImplementationType == typeof(PipelineComponentsPublisher)
            || descriptor.ImplementationType == typeof(Fdw.Operations.Escalation.EscalationBackgroundService)
            || descriptor.ImplementationType == typeof(ExecutionMonitorRunSweep));

    [Given("a host whose PipelineRuns row names the operational store {string} and says it carries out no runs")]
    public void AHostThatCarriesOutNoRuns(string store) => TheRowStates(store, hostsQueuedRuns: false, hostsRuns: false);

    [Given("a host with no PipelineRuns row")]
    public void AHostWithNoRow() => _services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns(HostName, null, carriesOutRuns: false, takesQueuedRuns: false));

    [Given("a host whose PipelineRuns row names the operational store {string}")]
    public void AHostThatNamesTheOperationalStore(string store) => TheRowStates(store, hostsQueuedRuns: true);

    [Given("a host whose pipeline runs were not read")]
    public static void AHostWhosePipelineRunsWereNotRead()
    {
        // The Host domain registered nothing: the collection holds no IHostPipelineRuns.
    }

    [When("the host registers its pipeline execution")]
    public void TheHostRegisters() => _registered = PipelineExecutionRegistration.RegisterPipelineExecutionQueue(_services);

    [Then("the registration fails with the code of a host whose pipeline runs were not registered")]
    public void TheRegistrationFails()
    {
        var registered = _registered.ShouldNotBeNull();
        Assert.True(registered.IsFailure);
        Assert.Contains(PipelineTypesLog<PipelineExecutionHostedServicesSteps>.HostPipelineRunsNotRegistered(NullLogger<PipelineExecutionHostedServicesSteps>.Instance).Code, registered.Messages.Select(message => message.Code));
    }

    [Then("it registers {int} hosted services")]
    public void ItRegistersHostedServices(int count) => Assert.Equal(count, Hosted().Count);

    [Then("it registers the stop grace")]
    public void ItRegistersTheStopGrace() => Assert.Contains(_services, descriptor => descriptor.ServiceType == typeof(PipelineStopGrace));

    [Then("it registers the wait evaluation monitor")]
    public void ItRegistersTheWaitEvaluationMonitor() => Assert.Contains(_services, descriptor => descriptor.ServiceType == typeof(WaitEvaluationMonitor));

    [Then("the first hosted service is the holder of the claim settings")]
    public void TheFirstIsTheHolder()
    {
        Assert.NotNull(Hosted()[0].ImplementationFactory);
        Assert.Contains(_services, descriptor => descriptor.ServiceType == typeof(PipelineRunClaimSettingsHolder));
    }

    [Then("the ExecutionMonitor run sweep is one of the hosted services")]
    public void TheSweepIsOne() => Assert.Contains(Hosted(), descriptor => descriptor.ImplementationType == typeof(ExecutionMonitorRunSweep));

    [Then("the removal of ended run grants is one of the hosted services")]
    public void TheRemovalOfEndedGrantsIsOne() => Assert.Contains(Hosted(), descriptor => descriptor.ImplementationType == typeof(RunGrantSweep));

    // A pipeline type and the runner of its run mode are never separated by a package boundary (FDW-6141): the Interactive type is in this assembly, so its runner is too.
    [Then("it registers the queued runner and the at-once runner")]
    public void ItRegistersBothRunners() => Assert.Equal(
        new Type?[] { typeof(AtOnceRunner), typeof(QueuedPipelineRunner) },
        _services.Where(descriptor => descriptor.ServiceType == typeof(IPipelineRunner)).Select(descriptor => descriptor.ImplementationType).OrderBy(type => type?.Name, StringComparer.Ordinal).ToArray());

    private void TheRowStates(string store, bool hostsQueuedRuns, bool hostsRuns = true)
        => _services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns(HostName, store, hostsRuns, hostsQueuedRuns));

    private List<ServiceDescriptor> Hosted() => [.. _services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService))];
}
