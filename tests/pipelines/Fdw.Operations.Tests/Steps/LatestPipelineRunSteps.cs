using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of LatestPipelineRuns.feature: the real <see cref="ExecutionTrackingService"/> over a mocked gateway that answers as the stores do (the
/// grouped newest time of the names asked, the run rows at those times, the items by Id), keeping every request it was sent (FDW-4350, FDW-9639).
/// They replace the xUnit cases of ExecutionTrackingServiceLatestRunsTests.
/// </summary>
[Binding]
internal sealed class LatestPipelineRunSteps
{
    private static readonly Guid TenantA = Guid.Parse("0a000000-0000-0000-0000-00000000000a");
    private static readonly Guid SystemTenant = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");
    private static readonly DateTimeOffset Older = new(2026, 11, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Newer = new(2026, 11, 7, 11, 0, 0, TimeSpan.Zero);

    private readonly Mock<IDataGateway> _gateway = new();
    private readonly List<IDataCommand> _commands = [];
    private readonly List<LatestRunRow> _runs = [];
    private readonly Dictionary<string, Guid> _labels = new(StringComparer.Ordinal);
    private ExecutionTrackingService? _tracker;
    private IAuthenticationContext _caller = InTenantA(global: false);
    private int? _pieceSize = 500;
    private bool _itemsVisible = true;
    private Action<Dictionary<string, object?>>? _corrupt;
    private Result<IReadOnlyDictionary<string, IExecutionItem>>? _answer;

    [Given("the pipeline runs")]
    public void ThePipelineRuns(DataTable runs)
        => _runs.AddRange(runs.Rows.Select(row => new LatestRunRow(
            row["pipeline"], string.Equals(row["written"], "newer", StringComparison.Ordinal) ? Newer : Older, Label(row["run"]), row["state"])));

    [Given("{int} pipelines {string} to {string} each have one run")]
    public void PipelinesEachHaveOneRun(int count, string first, string last)
    {
        Assert.Equal("P0", first);
        Assert.Equal("P" + (count - 1).ToString(CultureInfo.InvariantCulture), last);
        _runs.AddRange(Enumerable.Range(0, count).Select(i => new LatestRunRow("P" + i.ToString(CultureInfo.InvariantCulture), Older, Guid.NewGuid(), "Completed")));
    }

    [Given("the tracker reads names in pieces of {int}")]
    public void TheTrackerReadsInPiecesOf(int size) => _pieceSize = size;

    [Given("the tracker states no piece size for the latest runs")]
    public void TheTrackerStatesNoPieceSize() => _pieceSize = null;

    [Given("the latest runs are read by a caller acting in the global tenant")]
    public void ReadByAGlobalCaller() => _caller = InTenantA(global: true);

    [Given("the latest runs are read by a run of the global tenant")]
    public void ReadByAGlobalRun()
        => _caller = new TenantRunAuthenticationContext(Guid.NewGuid(), "Orders", Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"), ["etl-runner"], []);

    [Given("the caller cannot read the runs' execution items")]
    public void TheCallerCannotReadTheItems() => _itemsVisible = false;

    [Given("the store answers the newest time {string} as a DateTime")]
    public void TheStoreAnswersTheNewestTimeAsADateTime(string column)
        => _corrupt = row =>
        {
            if (row.ContainsKey(column))
                row[column] = Older.UtcDateTime;
        };

    [Given("the store answers the run row's {string} as text")]
    public void TheStoreAnswersAsText(string column)
        => _corrupt = row =>
        {
            if (row.ContainsKey(column))
                row[column] = string.Equals(column, "Id", StringComparison.Ordinal) ? "not-a-guid" : "2026-11-07";
        };

    [When("the latest runs of {string} are read")]
    public Task TheLatestRunsAreRead(string names) => Read([.. names.Split(',').Select(name => string.IsNullOrWhiteSpace(name) ? name : name.Trim())]);

    [When("the latest runs of the {int} pipelines are read")]
    public Task TheLatestRunsOfThePipelinesAreRead(int count) => Read([.. Enumerable.Range(0, count).Select(i => "P" + i.ToString(CultureInfo.InvariantCulture))]);

    [When("the latest runs of no pipelines are read")]
    public Task NoPipelinesAreRead() => Read([]);

    [Then("the latest runs read succeeds")]
    public void TheReadSucceeds() => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).IsSuccess, Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).CurrentMessage);

    [Then("the latest runs read is refused")]
    public void TheReadIsRefused() => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).IsFailure);

    [Then("the latest runs read is refused, naming {string}")]
    public void TheReadIsRefusedNaming(string named) => Refused(named);

    [Then("the latest runs read is refused, naming {string} and {string}")]
    public void TheReadIsRefusedNamingBoth(string first, string second) => Refused(first, second);

    [Then("the latest run of {string} is {string}, {string}")]
    public void TheLatestRunIs(string pipeline, string run, string state)
    {
        var item = Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).ShouldHaveSucceeded()![pipeline];
        Assert.Equal(Label(run), item.Id);
        Assert.Equal(state, item.State.Name);
    }

    [Then("the latest runs answer {string}")]
    public void TheLatestRunsAnswer(string pipeline) => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).ShouldHaveSucceeded()!.ContainsKey(pipeline));

    [Then("the latest runs do not answer {string}")]
    public void TheLatestRunsDoNotAnswer(string pipeline) => Assert.False(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).ShouldHaveSucceeded()!.ContainsKey(pipeline));

    [Then("the latest runs answer {int} pipeline(s)")]
    public void TheLatestRunsAnswerCount(int count) => Assert.Equal(count, Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).ShouldHaveSucceeded()!.Count);

    [Then("the latest runs read made {int} requests")]
    public void TheReadMadeRequests(int count) => Assert.Equal(count, _commands.Count);

    [Then("the run row read names the columns {string}")]
    public void TheRowReadNamesTheColumns(string columns)
    {
        var rowRead = Assert.Single(_commands.OfType<QueryCommand<Dictionary<string, object?>>>(), c => c.Aggregation is null);
        var named = Assert.IsAssignableFrom<IEnumerable<string>>(rowRead.Projection?.PropertyNames);
        Assert.Equal(columns.Split(',', StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
    }

    [Then("every request of the latest runs read keeps to tenant A")]
    public void EveryRequestKeepsToTenantA()
        => Assert.All(_commands, command => Assert.Contains(Conditions(FilterOf(command)), c => c.PropertyName == "TenantId" && Equals(c.Value, TenantA)));

    [Then("every request of the latest runs read leaves out only the system tenant")]
    public void EveryRequestLeavesOutTheSystemTenant() => Assert.All(_commands, command => LeavesOutTheSystemTenant(FilterOf(command)));

    [Then("every run row request of the latest runs read leaves out only the system tenant")]
    public void EveryRowRequestLeavesOutTheSystemTenant()
        => Assert.All(_commands.OfType<QueryCommand<Dictionary<string, object?>>>(), command => LeavesOutTheSystemTenant(command.Filter));

    [Then("the Operations option's latest runs piece size is at least 1")]
    public static void ThePieceSizeIsAtLeastOne() => Assert.True(OperationsServiceTypes.LatestRunsChunkSize >= 1);

    private static IAuthenticationContext InTenantA(bool global)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(TenantA);
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        caller.SetupGet(c => c.Claims).Returns(global
            ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" }
            : new Dictionary<string, object>(StringComparer.Ordinal));
        return caller.Object;
    }

    private static void LeavesOutTheSystemTenant(IFilterExpression? filter)
    {
        var tenant = Assert.Single(Conditions(filter), c => c.PropertyName == "TenantId");
        Assert.Equal("NotEqual", tenant.Operator.Name);
        Assert.Equal(SystemTenant, tenant.Value);
    }

    private static IFilterExpression? FilterOf(IDataCommand command) => command switch
    {
        QueryCommand<Dictionary<string, object?>> rows => rows.Filter,
        QueryCommand<ExecutionItem> items => items.Filter,
        _ => null,
    };

    private static IEnumerable<FilterCondition> Conditions(IFilterExpression? filter) => Conditions((filter as FilterExpression)?.Root);

    private static IEnumerable<FilterCondition> Conditions(IFilterNode? node)
        => node is FilterGroup group ? group.Nodes.SelectMany(Conditions) : node is FilterCondition condition ? [condition] : [];

    private static List<object?> Values(IFilterExpression? filter, string property)
        => [.. (IEnumerable<object?>)Conditions(filter).Single(c => c.PropertyName == property).Value!];

    // The columns a store returns of a run row (FDW-988): CreateDate is a Metadata field, left out unless the read names it, and a read that names its
    // columns gets those (OPERATIONS-61153).
    private static Dictionary<string, object?> Returned(QueryCommand<Dictionary<string, object?>> query, Dictionary<string, object?> row)
    {
        var named = query.Projection?.PropertyNames;
        return row
            .Where(c => named is not null ? named.Contains(c.Key, StringComparer.OrdinalIgnoreCase) : !string.Equals(c.Key, "CreateDate", StringComparison.Ordinal))
            .ToDictionary(c => c.Key, c => c.Value, StringComparer.OrdinalIgnoreCase);
    }

    private void Refused(params string[] named)
    {
        Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).IsFailure);
        var message = Assert.IsType<string>(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<string, IExecutionItem>>>(_answer).CurrentMessage);
        Assert.All(named, text => Assert.Contains(text, message, StringComparison.Ordinal));
    }

    // A run's label in the table: an Id as written, or a name that stands for an Id of its own.
    private Guid Label(string run)
    {
        if (Guid.TryParse(run, out var id))
            return id;

        if (!_labels.TryGetValue(run, out var labelled))
            _labels[run] = labelled = Guid.NewGuid();
        return labelled;
    }

    private async Task Read(IReadOnlyCollection<string> names)
    {
        _tracker ??= Tracker();
        _commands.Clear();
        _answer = await _tracker.GetLatestRuns(names, TestContext.Current.CancellationToken);
    }

    // The gateway answers the way the stores do: the grouped newest time of the names asked, the rows at those times, the items by Id.
    private ExecutionTrackingService Tracker()
    {
        _gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) =>
            {
                _commands.Add(command);
                var query = (QueryCommand<Dictionary<string, object?>>)command;
                return Task.FromResult(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(query.Aggregation is null ? RowsAsked(query) : NewestAsked(query)));
            });
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) =>
            {
                _commands.Add(command);
                return Task.FromResult(Result<IEnumerable<ExecutionItem>>.Succeeded(_itemsVisible ? ItemsAsked((QueryCommand<ExecutionItem>)command) : []));
            });

        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(_caller);
        return new ExecutionTrackingService(
            new GatewayProvider(_gateway.Object), NullLoggerFactory.Instance, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb", 3,
            latestRunsChunkSize: _pieceSize);
    }

    private IEnumerable<Dictionary<string, object?>> NewestAsked(QueryCommand<Dictionary<string, object?>> query)
    {
        var names = Values(query.Filter, "PipelineName");
        return _runs
            .Where(r => names.Contains(r.Pipeline))
            .GroupBy(r => r.Pipeline, StringComparer.OrdinalIgnoreCase)
            .Select(g => Corrupted(new Dictionary<string, object?>(StringComparer.Ordinal) { ["PipelineName"] = g.Key, ["NewestAt"] = g.Max(r => r.At) }));
    }

    private IEnumerable<Dictionary<string, object?>> RowsAsked(QueryCommand<Dictionary<string, object?>> query)
    {
        var names = Values(query.Filter, "PipelineName");
        var times = Values(query.Filter, "CreateDate");
        return _runs
            .Where(r => names.Contains(r.Pipeline) && times.Contains(r.At))
            .Select(r => Corrupted(Returned(query, new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = r.Id, ["PipelineName"] = r.Pipeline, ["CreateDate"] = r.At })));
    }

    private Dictionary<string, object?> Corrupted(Dictionary<string, object?> row)
    {
        _corrupt?.Invoke(row);
        return row;
    }

    private IEnumerable<ExecutionItem> ItemsAsked(QueryCommand<ExecutionItem> query)
    {
        var ids = Values(query.Filter, "Id");
        return _runs.Where(r => ids.Contains(r.Id)).Select(r => new ExecutionItem
        {
            Id = r.Id, RootExecutionItemId = r.Id, ItemType = "Job", Name = r.Pipeline + "_20261107", State = r.State, TenantId = TenantA,
        });
    }

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
