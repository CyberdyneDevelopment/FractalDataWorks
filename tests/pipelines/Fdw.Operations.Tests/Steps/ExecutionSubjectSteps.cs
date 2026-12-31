using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionSubjects.feature: the real execution tracker over the store held in memory reads a subject's executions and records new ones
/// (FDW-9505). The caller and the refusal steps are ExecutionItemReachSteps', over the same scenario.
/// </summary>
[Binding]
internal sealed class ExecutionSubjectSteps
{
    // The global tenant, the one the Background's caller acts in.
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    private static readonly Dictionary<string, Guid?> StatedSubjects = new(StringComparer.Ordinal)
    {
        ["any"] = null,
        ["none"] = null,
        ["the empty Id"] = Guid.Empty,
    };

    private readonly ExecutionItemReachScenario _scenario;
    private readonly Dictionary<string, Guid> _subjects = new(StringComparer.Ordinal);
    private List<string> _read = [];
    private IExecutionItem? _recorded;

    public ExecutionSubjectSteps(ExecutionItemReachScenario scenario) => _scenario = scenario;

    [Given("the executions")]
    public void GivenTheExecutions(DataTable executions)
    {
        foreach (var row in executions.Rows)
        {
            var id = Guid.NewGuid();
            var ended = row["ended"].Length == 0 ? (DateTimeOffset?)null : Moment(row["ended"]);
            var item = new ExecutionItem
            {
                Id = id,
                RootExecutionItemId = id,
                ItemType = row["type"],
                Name = row["item"],
                State = ended is null ? "Running" : "Completed",
                TenantId = Global,
                SubjectId = Subject(row["subject"]),
                CreatedAt = Moment(row["created"]),
                CompletedAt = ended,
            };
            _scenario.Store.Items.Add(item);
            _scenario.Items[row["item"]] = item;
        }
    }

    [When("the running {string} executions of {string} are read")]
    public async Task WhenTheRunningExecutionsAreRead(string type, string subject)
        => Read(await Tracker().Running(ExecutionItemTypes.ByName(type), Subject(subject), TestContext.Current.CancellationToken));

    [When("the newest {int} ended {string} executions of {string} are read")]
    public async Task WhenTheNewestEndedExecutionsAreRead(int count, string type, string subject)
        => Read(await Tracker().NewestEnded(ExecutionItemTypes.ByName(type), Known(subject), count, TestContext.Current.CancellationToken));

    [When("the last {string} execution of {string} is read")]
    public async Task WhenTheLastExecutionIsRead(string type, string subject)
    {
        var last = await Tracker().Last(ExecutionItemTypes.ByName(type), Known(subject), TestContext.Current.CancellationToken);
        _scenario.Last = last.WithoutValue();
        _read = last.HasSucceeded(out var lastValue) ? [.. lastValue!.Found.Select(item => item.Name)] : [];
    }

    [When("the {string} executions of {string} that ended from {string} to {string} are read")]
    public async Task WhenTheExecutionsThatEndedAreRead(string type, string subject, string from, string to)
        => Read(await Tracker().EndedBetween(ExecutionItemTypes.ByName(type), Subject(subject), Moment(from), Moment(to), TestContext.Current.CancellationToken));

    [When("the caller records a {string} execution of {string}")]
    public async Task WhenTheCallerRecordsAnExecution(string type, string subject)
        => await Record(type, subject, parentId: null);

    [When("the caller records a {string} execution of {string} under the execution {string}")]
    public async Task WhenTheCallerRecordsAnExecutionUnder(string type, string subject, string parent)
        => await Record(type, subject, _scenario.Items[parent].Id);

    [Then("the executions read are {string}")]
    public void ThenTheExecutionsReadAre(string read)
    {
        Assert.True(_scenario.Last?.IsSuccess, _scenario.Last?.CurrentMessage);
        Assert.Equal(read.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), _read);
    }

    [Then("the execution recorded is a child of {string}")]
    public void ThenTheExecutionRecordedIsAChildOf(string parent)
        => Assert.Equal(_scenario.Items[parent].Id, Recorded().ParentId);

    [Then("the execution recorded roots its own tree")]
    public void ThenTheExecutionRecordedRootsItsOwnTree()
        => Assert.Equal(Recorded().Id, Stored().RootExecutionItemId);

    [Then("the execution recorded is in the tree of {string}")]
    public void ThenTheExecutionRecordedIsInTheTreeOf(string item)
        => Assert.Equal(_scenario.Items[item].RootExecutionItemId, Stored().RootExecutionItemId);

    private async Task Record(string type, string subject, Guid? parentId)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        var recorded = await Tracker().CreateItem(
            ExecutionItemTypes.ByName(type), "Recorded", Global, Subject(subject), dueAt: null, parentId: parentId, cancellationToken: TestContext.Current.CancellationToken);
        _scenario.Last = recorded.WithoutValue();
        _recorded = recorded.HasSucceeded(out var recordedValue) ? recordedValue : null;
    }

    private void Read(Result<IReadOnlyList<IExecutionItem>> read)
    {
        _scenario.Last = read.WithoutValue();
        _read = read.HasSucceeded(out var readValue) ? [.. readValue!.Select(item => item.Name)] : [];
    }

    private IExecutionItem Recorded()
    {
        Assert.True(_scenario.Last?.IsSuccess, _scenario.Last?.CurrentMessage);
        return Assert.IsAssignableFrom<IExecutionItem>(_recorded);
    }

    // The row the tracker wrote for the item it recorded.
    private ExecutionItem Stored()
    {
        var id = Recorded().Id;
        return Assert.Single(_scenario.Store.Items, item => item.Id == id);
    }

    // A subject the feature speaks of by a word: these words state no subject or the empty Id, and any other word is one subject.
    private Guid? Subject(string word) => StatedSubjects.TryGetValue(word, out var stated) ? stated : Known(word);

    private Guid Known(string word)
    {
        if (!_subjects.TryGetValue(word, out var subject))
        {
            subject = Guid.NewGuid();
            _subjects[word] = subject;
        }

        return subject;
    }

    private static DateTimeOffset Moment(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private ExecutionTrackingService Tracker()
    {
        var accessor = new ExecutionItemReachAccessor(_scenario.Caller);
        return new(_scenario.Store.Gateways, NullLoggerFactory.Instance, accessor, _scenario.Reach.Scopes(accessor), "OpsDb", 3);
    }
}
