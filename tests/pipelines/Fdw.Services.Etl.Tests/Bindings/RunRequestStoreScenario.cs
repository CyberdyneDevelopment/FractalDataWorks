using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Fdw.Services.Pipelines;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The state the steps of PipelineRunRequests.feature share: the real <see cref="PipelineRunRequestStore"/> over a mocked gateway, tracker and hosts
/// provider, each run the scenario speaks of by its name, every call the gateway was given, and what each step answered (FDW-3216, FDW-4084). It gives
/// back the operational connection the scenario found when it is disposed.
/// </summary>
internal sealed class RunRequestStoreScenario
{
    /// <summary>The tenant every run of the scenario belongs to.</summary>
    public static readonly Guid Tenant = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    /// <summary>The id of this host's Host row.</summary>
    public static readonly Guid ThisHost = Guid.Parse("dddddddd-0000-0000-0000-000000000001");

    /// <summary>The id of another host's Host row.</summary>
    public static readonly Guid OtherHost = Guid.Parse("dddddddd-0000-0000-0000-000000000002");

    /// <summary>The name of a run of no tenant.</summary>
    public const string NoTenantRun = "a run of no tenant";

    private static readonly DateTimeOffset Created = new(2026, 10, 29, 20, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<string, PipelineExecutionRequest> _runs = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Mock<IExecutionItem>> _items = [];
    private readonly List<EtlPipelineRunRequestKey> _otherKeys = [];
    private string _hostName = string.Empty;
    private PipelineRunRequestStore? _store;

    /// <summary>Gets the pipeline runs the store's host states, as its PipelineRuns row would.</summary>
    public StatedPipelineRuns PipelineRuns { get; } = new();

    /// <summary>Gets the gateway the store writes and reads through.</summary>
    public Mock<IDataGateway> Gateway { get; } = new();

    /// <summary>Gets the execution tracker the store reads and closes runs through.</summary>
    public Mock<IExecutionTracker> Tracker { get; } = new();

    /// <summary>Gets the execution items the store's transactions wrote.</summary>
    public List<ExecutionItemWrite> Written { get; } = [];

    /// <summary>Gets the hosts provider the store reads its Host row from.</summary>
    public Mock<IHostConfigurationProvider> Hosts { get; } = new();

    /// <summary>Gets the store's logger.</summary>
    public Mock<ILogger<PipelineRunRequestStore>> Logger { get; } = new();

    /// <summary>Gets every call the gateway was given, in order.</summary>
    public List<(IDataCommand Command, DataStoreTarget Target)> Calls { get; } = [];

    /// <summary>Gets what each step's call of the store answered, by the run it was for.</summary>
    public Dictionary<string, IGenericResult> Answers { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets what the store's recovery answered.</summary>
    public IGenericResult<PipelineRunRecovery>? Recovery { get; set; }

    /// <summary>Gets or sets what the last start-again answered.</summary>
    public IGenericResult<PipelineExecutionRequest>? StartedAgain { get; set; }

    /// <summary>Gets the store, built once the host is known.</summary>
    public PipelineRunRequestStore Store => _store!;

    /// <summary>Gets the host's application name.</summary>
    public string HostName => _hostName;

    /// <summary>Builds the store for the host of the given application name, its Host row this host's.</summary>
    public void BuildFor(string hostName)
    {
        _hostName = hostName;
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(Gateway.Object);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(hostName);
        HostRowIs(ThisHost);
        Tracker.Setup(t => t.GetEvents(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<IExecutionEvent>>.Success([]));
        Logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var services = new ServiceCollection().AddSingleton(gateways.Object).AddSingleton(Tracker.Object).AddSingleton(Transactions()).AddSingleton(new PipelineRunControl()).AddSingleton(accessor.Object)
            .AddSingleton(Mock.Of<IEffectiveSettingsProvider>())
            .AddSingleton(environment.Object).AddSingleton(Hosts.Object).AddSingleton<IPipelineRunOrigins>(TestRunOrigins.Create(hostName))
            // A host off a slot, so recovery takes up every row of the host as it did before FDW-8432; the slot cases are AStandbyCopyTakesUpNoStoredRun.feature.
            .AddSingleton(TestRunOrigins.Role(null)).BuildServiceProvider();
        _store = new PipelineRunRequestStore(services.GetRequiredService<IServiceScopeFactory>(), PipelineRuns, Logger.Object);
    }

    /// <summary>The Host row the hosts provider answers for the host's application name.</summary>
    public void HostRowIs(Guid id) => Hosts
        .Setup(h => h.Get(_hostName, It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<IHostImplementationConfiguration>.Success(new HostImplementationConfiguration { Id = id, Name = _hostName }));

    /// <summary>The run of the given name: the one the scenario spoke of before, or a new one of the scenario's tenant with "Size" 5.</summary>
    public PipelineExecutionRequest Run(string name)
    {
        if (!_runs.TryGetValue(name, out var run))
        {
            run = string.Equals(name, NoTenantRun, StringComparison.Ordinal)
                ? new PipelineExecutionRequest { ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = "running-one", TriggerSource = "Api", RunRoles = ["DataWriter"] }
                : Request(name, "Size", 5);
            _runs[name] = run;
        }

        return run;
    }

    /// <summary>Gives the run of the given name in place of the one the scenario would make.</summary>
    public void RunIs(string name, PipelineExecutionRequest run) => _runs[name] = run;

    /// <summary>A request of the scenario's tenant for the pipeline of the given name, its one parameter holding the value, acting for no person.</summary>
    public static PipelineExecutionRequest Request(string pipeline, string parameter, object value) => Request(pipeline, parameter, value, null, null);

    /// <summary>A request of the scenario's tenant for the pipeline of the given name, its one parameter holding the value, for the person and the chain stated.</summary>
    public static PipelineExecutionRequest Request(string pipeline, string parameter, object value, Guid? person, Guid? continues) => new()
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Guid.NewGuid(),
        PipelineName = pipeline,
        TriggerSource = "Api",
        TenantId = Tenant,
        RunRoles = ["DataWriter"],
        Parameters = new Dictionary<string, object?> { [parameter] = value },
        PersonId = person,
        ContinuesRun = continues,
    };

    /// <summary>The id of the run the scenario speaks of by the name, or the id the name is when it is one.</summary>
    public Guid IdOf(string run) => Guid.TryParse(run, out var id) ? id : Run(run).ExecutionId;

    /// <summary>The writes (insert, update, delete) answer in turn, then succeed with one row; every call is noted.</summary>
    public void WritesReturn(params IGenericResult<int>[] results)
    {
        var next = new Queue<IGenericResult<int>>(results);
        Gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) =>
            {
                Calls.Add((command, target));
                return Task.FromResult(next.Count > 0 ? next.Dequeue() : GenericResult<int>.Success(1));
            });
    }

    /// <summary>The rows of this host come back from the filtered read; the key read, across every host, also holds the rows other hosts keep.</summary>
    public void RowsAre(IReadOnlyList<EtlPipelineRunRequestRecord> rows)
    {
        Gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) =>
            {
                Calls.Add((command, target));
                return Task.FromResult<IGenericResult<IEnumerable<EtlPipelineRunRequestRecord>>>(GenericResult<IEnumerable<EtlPipelineRunRequestRecord>>.Success(rows));
            });
        Gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestKey>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) =>
            {
                Calls.Add((command, target));
                IEnumerable<EtlPipelineRunRequestKey> keys = [.. rows.Select(row => new EtlPipelineRunRequestKey { ExecutionId = row.ExecutionId, HostId = row.HostId }), .. _otherKeys];
                return Task.FromResult<IGenericResult<IEnumerable<EtlPipelineRunRequestKey>>>(GenericResult<IEnumerable<EtlPipelineRunRequestKey>>.Success(keys));
            });
    }

    /// <summary>Another host, or none, keeps the request of the run.</summary>
    public void OtherHostHolds(Guid executionId, Guid? host) => _otherKeys.Add(new EtlPipelineRunRequestKey { ExecutionId = executionId, HostId = host });

    /// <summary>The row this host keeps for the run.</summary>
    public static EtlPipelineRunRequestRecord Row(PipelineExecutionRequest request, DateTimeOffset? heldUntil, int restarts) => new()
    {
        ExecutionId = request.ExecutionId,
        TenantId = Tenant,
        Request = PipelineRunRequestJson.Write(request, NullLogger.Instance).Value!,
        HeldUntil = heldUntil,
        HostId = ThisHost,
        Restarts = restarts,
    };

    /// <summary>The run's record, in the state, made the given minutes before the scenario's moment.</summary>
    public void ItemIs(Guid id, IExecutionStateType state, int minutesOld)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        item.SetupGet(i => i.State).Returns(state);
        item.SetupGet(i => i.CreatedAt).Returns(Created.AddMinutes(-minutesOld));
        _items[id] = item;
        Tracker.Setup(t => t.GetItem(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
    }

    /// <summary>Sets the parent of the run's record.</summary>
    public void ParentIs(Guid id, Guid parent) => _items[id].SetupGet(i => i.ParentId).Returns(parent);

    /// <summary>No unstarted record is listed.</summary>
    public void NoUnstartedRecordsWithoutRow() => Tracker
        .Setup(t => t.ListExecutions(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IExecutionItemType?>(), It.IsAny<IExecutionStateType?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<IPagedResponse<IExecutionItem>>.Success(new PagedResponse<IExecutionItem>([], 1, 100, 0)));

    /// <summary>The unstarted records of the state that the recovery's list reads.</summary>
    public void Listed(IExecutionStateType state, IReadOnlyList<Guid> ids) => Tracker
        .Setup(t => t.ListExecutions(1, 100, ExecutionItemTypes.Job, state, null, null, It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<IPagedResponse<IExecutionItem>>.Success(new PagedResponse<IExecutionItem>([.. ids.Select(ListedItem)], 1, 100, ids.Count)));

    /// <summary>The tracker answers every run as an open run with no record under it.</summary>
    public void RunsAreOpen()
    {
        Tracker
            .Setup(t => t.Close(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        Tracker
            .Setup(t => t.GetChildren(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IExecutionItem>>.Success([]));
        Tracker
            .Setup(t => t.GetItem(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => GenericResult<IExecutionItem>.Success(Item(id, ExecutionStateTypes.Running)));
        Tracker
            .Setup(t => t.Hold(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => GenericResult<HeldExecutionItem>.Success(new HeldExecutionItem(Item(id, ExecutionStateTypes.Running), Tenant, null)));
    }

    /// <summary>The tracker answers one record, in the state, under the run.</summary>
    public void RecordUnder(Guid run, Guid record, IExecutionStateType state)
    {
        Tracker
            .Setup(t => t.GetChildren(run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IExecutionItem>>.Success([Item(record, state)]));
        Tracker
            .Setup(t => t.Hold(record, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<HeldExecutionItem>.Success(new HeldExecutionItem(Item(record, state), Tenant, null)));
    }

    /// <summary>The run is running, with one stage whose events are the given committed loads.</summary>
    public void StageWithEvents(Guid run, IReadOnlyList<Dictionary<string, object?>> committed)
    {
        ItemIs(run, ExecutionStateTypes.Running, 5);
        var stage = new Mock<IExecutionItem>();
        stage.SetupGet(i => i.Id).Returns(Guid.NewGuid());
        stage.SetupGet(i => i.Name).Returns("Stage 1");
        stage.SetupGet(i => i.CreatedAt).Returns(Created);
        stage.SetupGet(i => i.State).Returns(ExecutionStateTypes.Running);
        Tracker
            .Setup(t => t.ListExecutions(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IExecutionItemType?>(), It.IsAny<IExecutionStateType?>(), It.IsAny<string?>(), run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPagedResponse<IExecutionItem>>.Success(new PagedResponse<IExecutionItem>([stage.Object], 1, 200, 1)));
        Tracker
            .Setup(t => t.GetEvents(stage.Object.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IExecutionEvent>>.Success([.. committed.Select(data =>
            {
                var recorded = new Mock<IExecutionEvent>();
                recorded.SetupGet(r => r.EventType).Returns(Fdw.Services.Etl.Graphs.ExecutionFlowReporter.DestinationCommittedEvent);
                recorded.SetupGet(r => r.Data).Returns(data);
                return recorded.Object;
            })]));
    }

    /// <summary>The commands of the given type the gateway was given.</summary>
    public IEnumerable<T> CallsOf<T>() => Calls.Select(call => call.Command).OfType<T>();

    /// <summary>Checks the filter holds one condition alone: the property equal to the value.</summary>
    public static void OnlyCondition(IFilterExpression? filter, string property, object value)
    {
        var root = filter?.Root;
        IReadOnlyList<FilterCondition> conditions = root is FilterGroup group ? [.. group.Nodes.Cast<FilterCondition>()] : root is FilterCondition one ? [one] : [];
        var condition = Assert.Single(conditions);
        Assert.Equal(property, condition.PropertyName);
        Assert.Equal("Equal", condition.Operator.Name);
        Assert.Equal(value, condition.Value);
    }

    private static IExecutionItem ListedItem(Guid id)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        return item.Object;
    }

    private static IExecutionItem Item(Guid id, IExecutionStateType state)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        item.SetupGet(i => i.Name).Returns("daily-report");
        item.SetupGet(i => i.State).Returns(state);
        item.SetupGet(i => i.ItemType).Returns(ExecutionItemTypes.Job);
        return item.Object;
    }

    // The caller's rows go to the scenario's gateway; the items are written when no row failed.
    private IExecutionItemTransactions Transactions()
    {
        var unit = new Mock<IDataGatewayTransaction>();
        unit.Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => Gateway.Object.Execute<int>(command, target, token));
        var transactions = new Mock<IExecutionItemTransactions>();
        transactions
            .Setup(t => t.Write(It.IsAny<IReadOnlyList<ExecutionItemWrite>>(), It.IsAny<Func<IDataGatewayTransaction, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IReadOnlyList<ExecutionItemWrite> writes, Func<IDataGatewayTransaction, CancellationToken, Task<IGenericResult>> rows, CancellationToken token) =>
            {
                var own = await rows(unit.Object, token);
                if (own.IsFailure)
                    return own.ToNewResult<IReadOnlyList<HeldExecutionItem>>();

                Written.AddRange(writes);
                return GenericResult<IReadOnlyList<HeldExecutionItem>>.Success([]);
            });
        return transactions.Object;
    }
}
