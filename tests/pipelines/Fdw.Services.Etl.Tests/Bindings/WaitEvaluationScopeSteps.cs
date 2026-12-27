using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Evaluations.WaitEvaluationKit;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of WaitEvaluationScopes.feature (FDW-4611, FDW-9493, FDW-9495): the singleton gate and reporter over scoped evaluations of the run queue that record the tenant the ambient accessor holds at each call,
/// and which instance made it.
/// </summary>
[Binding]
internal sealed class WaitEvaluationScopeSteps
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
    private static readonly Guid Caller = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
    private static readonly Guid PipelineId = Guid.Parse("22222222-2222-4222-8222-222222222222");

    private readonly Calls _calls = new();
    private readonly AuthenticationContextAccessor _accessor = new();
    private ServiceProvider? _container;

    private sealed class Calls
    {
        private int _instances;

        public List<(string Call, Guid? Tenant, int Instance)> Made { get; } = [];

        public int NextInstance() => Interlocked.Increment(ref _instances);
    }

    // Records the tenant the ambient accessor holds at the moment each call is made, and which instance made it.
    private sealed class Probe(IAuthenticationContextAccessor accessor, Calls calls) : IEvaluations<RunQueue>
    {
        public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
            IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

        private readonly int _instance = calls.NextInstance();

        private void Record(string call)
        {
            lock (calls.Made)
            {
                calls.Made.Add((call, accessor.Current?.ActiveTenantId, _instance));
            }
        }

        public Task<IGenericResult<EvaluationReport>> Judge(RunQueue subject, CancellationToken cancellationToken = default)
        {
            Record("Judge");
            return Task.FromResult(GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], [])));
        }

        public Task<IGenericResult<EvaluationReport>> Judge(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IGenericResult<IReadOnlyList<Evaluation<RunQueue>>>> Attached(
            RunQueue subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, CancellationToken cancellationToken = default)
        {
            Record("Holds");
            return Task.FromResult(GenericResult<IReadOnlyList<EvaluationMatch>>.Success([]));
        }

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private void AddProbes(IServiceCollection services) =>
        services.AddScoped<IEvaluations<RunQueue>>(sp => new Probe(sp.GetRequiredService<IAuthenticationContextAccessor>(), _calls));

    private static PipelineExecutionRequest Request(Guid tenant) => new()
    {
        ExecutionId = Guid.NewGuid(), PipelineId = PipelineId, PipelineName = "Load", TriggerSource = "Api", TenantId = tenant, RunRoles = ["DataWriter"],
    };

    private static PipelineRunQueueEntry Waiting(Guid tenant) => new(new PipelineRunIdentity(Guid.NewGuid(), PipelineId, "Load", tenant), DateTimeOffset.UnixEpoch, null, null);

    private IEnumerable<Guid?> TenantsOf(string call) => _calls.Made.Where(made => string.Equals(made.Call, call, StringComparison.Ordinal)).Select(made => made.Tenant);

    [AfterScenario]
    public void GiveBack() => _container?.Dispose();

    [Given("the caller acts in its own tenant")]
    public void TheCallerActsInItsOwnTenant() => _accessor.Current = new SystemAuthenticationContext(Caller);

    [When("the gate checks a run of tenant A and then a run of tenant B")]
    public async Task TheGateChecks()
    {
        var gate = new WaitHoldGate(Scopes(_accessor, AddProbes), TimeProvider.System);
        var snapshot = new PipelineRunQueueSnapshot([], []);
        await gate.Check(Request(TenantA), Layer("Server", "Own"), snapshot, TestContext.Current.CancellationToken);
        await gate.Check(Request(TenantB), Layer("Server", "Own"), snapshot, TestContext.Current.CancellationToken);
    }

    [When("the wait reporter reports runs waiting for tenants A and B")]
    public Task TheReporterReports() =>
        new WaitEvaluationReporter(Scopes(_accessor, AddProbes), TimeProvider.System)
            .Report(new PipelineRunQueueSnapshot([], [Waiting(TenantA), Waiting(TenantB)]), TestContext.Current.CancellationToken);

    [When("the pipeline execution queue is registered in a container that validates scopes")]
    public void TheQueueIsRegistered()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostPipelineRuns>(new StatedPipelineRuns());
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        AddProbes(services);
        Assert.True(PipelineExecutionRegistration.RegisterPipelineExecutionQueue(services).IsSuccess);

        // ValidateScopes makes the container refuse a singleton that takes a scoped service; the monitor takes the gate and the reporter, so it is captive through them
        // unless they take the scope factory.
        _container = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Then("the rules that hold were asked under tenants A then B")]
    public void TheHoldsWereAsked() => Assert.Equal(new Guid?[] { TenantA, TenantB }, TenantsOf("Holds"));

    [Then("the caller still acts in its own tenant")]
    public void TheCallerStillActs() => Assert.Equal(Caller, Assert.IsAssignableFrom<IAuthenticationContext>(_accessor.Current).ActiveTenantId);

    [Then("{int} scoped objects were asked")]
    public void ScopedObjectsWereAsked(int count) => Assert.Equal(count, _calls.Made.Select(made => made.Instance).Distinct().Count());

    // The pipeline and the server, for each of the two tenants.
    [Then("the waits were reported under tenants A and B, {int} reports in all")]
    public void TheWaitsWereReported(int count)
    {
        Assert.Equal(new Guid?[] { TenantA, TenantB }, TenantsOf("Judge").Distinct().Order());
        Assert.Equal(count, TenantsOf("Judge").Count());
    }

    [Then("the wait monitor, the admission gate and the wait reporter all resolve")]
    public void TheyAllResolve()
    {
        var container = Assert.IsType<ServiceProvider>(_container);
        Assert.NotNull(container.GetRequiredService<WaitEvaluationMonitor>());
        Assert.NotNull(container.GetRequiredService<WaitHoldGate>());
        Assert.NotNull(container.GetRequiredService<WaitEvaluationReporter>());
    }
}
