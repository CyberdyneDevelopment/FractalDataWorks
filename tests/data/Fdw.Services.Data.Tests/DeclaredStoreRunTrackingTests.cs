using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// The run tracker over an operational store the host only declares (FDW-10424): no stored connection holds it, so every read and every transaction goes
/// through the store's configuration gateway, whose cache is on.
/// </summary>
public sealed class DeclaredStoreRunTrackingTests
{
    private const string Operations = "OpsDb";
    private static readonly Guid Tenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d19");

    private static readonly Guid OtherTenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d20");

    private readonly List<ExecutionItem> _items = [];
    private readonly List<ExecutionEvent> _events = [];
    private readonly Mock<IDataConnectionProvider> _storedConnections = new();
    private int _rivals;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunIsRecordedWithItsEvents()
    {
        var tracker = Tracker();

        var created = await tracker.CreateItem(ExecutionItemTypes.Workflow, "Nightly", Tenant, null, null, cancellationToken: TestContext.Current.CancellationToken);
        created.IsSuccess.ShouldBeTrue(created.CurrentMessage);
        var noted = await tracker.RecordEvent(created.Value!.Id, "Note", "first", null, "Ops", TestContext.Current.CancellationToken);

        noted.IsSuccess.ShouldBeTrue(noted.CurrentMessage);
        _items.ShouldHaveSingleItem().Name.ShouldBe("Nightly");
        _events.Select(e => e.SequenceNumber).ShouldBe([1, 2]);
        _storedConnections.VerifyNoOtherCalls();
    }

    // The other host's write drops nothing kept here, so the number is found only by a read that goes to the store.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnEventNumberAnotherHostTookIsReadAgainFromTheStore()
    {
        var tracker = Tracker();
        var created = await tracker.CreateItem(ExecutionItemTypes.Workflow, "Nightly", Tenant, null, null, cancellationToken: TestContext.Current.CancellationToken);
        created.IsSuccess.ShouldBeTrue(created.CurrentMessage);
        _rivals = 1;

        var noted = await tracker.RecordEvent(created.Value!.Id, "Note", "first", null, "Ops", TestContext.Current.CancellationToken);

        noted.IsSuccess.ShouldBeTrue(noted.CurrentMessage);
        _events.Select(e => $"{e.SequenceNumber} {e.EventType}").ShouldBe(["1 Created", "2 Rival", "3 Note"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonReadsTheirRunAndNoRunOfAnotherTenant()
    {
        var own = Stored("Nightly", Tenant);
        var other = Stored("Theirs", OtherTenant);
        var tracker = Tracker(person: true);

        var read = await tracker.GetItem(own, TestContext.Current.CancellationToken);
        var refused = await tracker.GetItem(other, TestContext.Current.CancellationToken);
        var listed = await tracker.ListExecutions(cancellationToken: TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value!.Name.ShouldBe("Nightly");
        FailureCategory.IsMissing(refused).ShouldBeTrue(refused.CurrentMessage);
        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        listed.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(own);
        _storedConnections.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonCancelsTheirOwnRunAndNoRunOfAnotherTenant()
    {
        var own = Stored("Nightly", Tenant);
        var other = Stored("Theirs", OtherTenant);
        var tracker = Tracker(person: true);

        var cancelled = await tracker.TransitionState(own, ExecutionStateTypes.Cancelled, "wrong day", "Ada", TestContext.Current.CancellationToken);
        var refused = await tracker.TransitionState(other, ExecutionStateTypes.Cancelled, "wrong day", "Ada", TestContext.Current.CancellationToken);

        cancelled.IsSuccess.ShouldBeTrue(cancelled.CurrentMessage);
        FailureCategory.IsMissing(refused).ShouldBeTrue(refused.CurrentMessage);
        _items.Select(item => $"{item.Name} {item.State}").ShouldBe(["Nightly Cancelled", "Theirs Scheduled"]);
        var recorded = _events.ShouldHaveSingleItem();
        recorded.ExecutionItemId.ShouldBe(own);
        recorded.Actor.ShouldBe("Ada");
        _storedConnections.VerifyNoOtherCalls();
    }

    private Guid Stored(string name, Guid tenant)
    {
        var item = new ExecutionItem { Name = name, ItemType = ExecutionItemTypes.Workflow.Name, TenantId = tenant };
        item.RootExecutionItemId = item.Id;
        _items.Add(item);
        return item.Id;
    }

    // The system context reaches every tenant; the person reaches theirs.
    private ExecutionTrackingService Tracker(bool person = false)
    {
        var caller = DeclaredStoreDoubles.Caller(system: !person);
        var reach = GenericResult<ExecutionTenantScope>.Success(person ? ExecutionTenantScope.Only(Tenant) : ExecutionTenantScope.Everything);
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(p => p.GetReference(Operations, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference(Operations, Guid.NewGuid(), true)));
        var configurationGateways = new Mock<IConfigurationGatewayProvider>();
        configurationGateways.Setup(g => g.Get(Operations)).Returns(GenericResult<IConfigurationGateway>.Success(DeclaredStoreDoubles.ConfigurationGateway(
            Operations,
            new DeclaredStoreDoubles.OneConnection(Connection()),
            caller,
            DeclaredStoreDoubles.Tree(new DataStoreTarget(Operations, "ops", "ExecutionItem"), new DataStoreTarget(Operations, "ops", "ExecutionEvent")))));
        var gateways = DeclaredStoreDoubles.Provider(
            DeclaredStoreDoubles.DataGateway(etl: false, _storedConnections.Object, stores.Object, configurationGateways.Object, caller, Mock.Of<IPlatformConnectionProvider>(MockBehavior.Strict)));
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReadItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>())).ReturnsAsync(reach);
        scopes.Setup(s => s.ToChangeItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>())).ReturnsAsync(reach);

        return new ExecutionTrackingService(gateways, NullLoggerFactory.Instance, caller, scopes.Object, Operations, eventAttempts: 3);
    }

    private IDataConnection Connection()
    {
        var connection = new Mock<IDataConnection>();
        connection.As<ITransactionalDataConnection>()
            .Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataConnectionTransaction>.Success(Unit()));
        connection
            .Setup(c => c.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, IDataContainer _, CancellationToken _) => GenericResult<IEnumerable<ExecutionItem>>.Success(
                [.. _items.Where(item => Meets(item, ((QueryCommand<ExecutionItem>)command).Filter?.Root)).Select(Copy)]));
        connection
            .Setup(c => c.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<ExecutionEvent>>.Success([.. _events.OrderByDescending(e => e.SequenceNumber).Take(1)]));
        return connection.Object;
    }

    // What a unit wrote is kept when it commits; an event whose number is taken is refused, as the table's unique index refuses it.
    private IDataConnectionTransaction Unit()
    {
        var pending = new List<Action>();
        var unit = new Mock<IDataConnectionTransaction>();
        unit.Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, IDataContainer _, CancellationToken _) => Write(command, pending));
        unit.Setup(u => u.Commit(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                pending.ForEach(keep => keep());
                return GenericResult.Success();
            });
        return unit.Object;
    }

    private IGenericResult<int> Write(IDataCommand command, List<Action> pending)
    {
        if (command is InsertCommand<ExecutionItem> items)
        {
            pending.Add(() => _items.AddRange(items.Data));
            return GenericResult<int>.Success(1);
        }

        if (command is UpdateCommand<ExecutionItem> update)
        {
            var changed = _items.Where(item => Meets(item, update.Filter?.Root)).ToList();
            pending.Add(() => changed.ForEach(item => item.State = update.Data.State));
            return GenericResult<int>.Success(changed.Count);
        }

        var events = ((InsertCommand<ExecutionEvent>)command).Data.ToList();
        if (_rivals > 0)
        {
            _rivals--;
            _events.Add(new ExecutionEvent { ExecutionItemId = events[0].ExecutionItemId, SequenceNumber = events[0].SequenceNumber, EventType = "Rival" });
        }

        if (_events.Exists(held => held.SequenceNumber == events[0].SequenceNumber))
            return GenericResult<int>.Failure(new GenericMessage("the event's number is taken"));

        pending.Add(() => _events.AddRange(events));
        return GenericResult<int>.Success(events.Count);
    }

    // A row is read as a copy, so a change reaches the store only through a committed update.
    private static ExecutionItem Copy(ExecutionItem item) => JsonSerializer.Deserialize<ExecutionItem>(JsonSerializer.Serialize(item))!;

    private static bool Meets(ExecutionItem item, IFilterNode? node) => node switch
    {
        null => true,
        FilterGroup group when group.Operator == LogicalOperator.And => group.Nodes.All(inner => Meets(item, inner)),
        FilterCondition { PropertyName: nameof(ExecutionItem.Id) } condition => Equals(condition.Value, item.Id),
        FilterCondition { PropertyName: nameof(ExecutionItem.TenantId) } condition => Equals(condition.Value, item.TenantId),
        FilterCondition { PropertyName: nameof(ExecutionItem.State) } condition => Equals(condition.Value, item.State),
        _ => throw new NotSupportedException($"The store of this test reads no condition {node}"),
    };
}
