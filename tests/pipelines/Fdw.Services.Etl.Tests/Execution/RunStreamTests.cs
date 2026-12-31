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
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// FDW-6140: the pieces a run gives its person are kept in order with a sequence the client resumes from. A piece is written for the person the run acts as and for nobody else (a run that acts as no person
/// writes none); a read after a sequence answers the pieces that follow it; only the person the pieces are addressed to reads them, or whoever the host's audience names; the two settings are required.
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class RunStreamTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Person = Guid.Parse("66666666-0000-0000-0000-000000000006");
    private static readonly Guid Other = Guid.Parse("77777777-0000-0000-0000-000000000007");
    private static readonly Guid First = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    private readonly StatedPipelineRuns _pipelineRuns = new("OpsDb");
    private readonly List<IDataCommand> _commands = [];
    private readonly List<EtlPipelineRunStreamRecord> _stored = [];
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
    private readonly List<IRunAudience> _audiences = [];
    private readonly Mock<IExecutionTracker> _tracker = new(MockBehavior.Strict);
    private readonly List<IDataCommand> _reads = [];
    private readonly Mock<IPipelineStatusBroadcaster> _broadcaster = new();
    private bool _push;
    private bool _sweepFails;
    private RunStreamSweeps? _sweeps;
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));

    public RunStreamTests()
    {
        SettingIs(SettingDefinitions.RunStreamRetentionSeconds, 3600);
        SettingIs(SettingDefinitions.RunStreamPageSize, 2);

        // A run that restarts none, and its restart; a test of a longer chain states its own.
        Item(First);
        Item(Second, restarts: First.ToString("D"));
    }

    // The execution item of a run as the tracker answers it: its tenant, and the run it restarts when it is a restart.
    private void Item(Guid id, object? restarts = null, Guid? tenant = null)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.TenantId).Returns(tenant is { } other ? other : Tenant);
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (restarts is not null)
            parameters["ContinuesRun"] = restarts;

        item.SetupGet(i => i.Parameters).Returns(parameters);
        _tracker.Setup(t => t.GetItem(id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
    }

    private void SettingIs(string name, int value)
    {
        _settings.Setup(s => s.Read<int>(name, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(value)));
    }

    private void SettingMissing(string name)
    {
        _settings.Setup(s => s.Read<int>(name, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Nothing));
    }

    private RunStream Sut(RunTenantReach? reach = null)
    {
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) =>
            {
                Store(command);
                return _sweepFails && command is DeleteCommand ? Failure.From(new GenericMessage("the sweep failed")) : Result<int>.Succeeded(1);
            });
        // An insert that names a column to return answers it for each row, as the store does.
        gateway.Setup(g => g.Execute<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) =>
            {
                command.ShouldBeAssignableTo<IReturningCommand>().ShouldNotBeNull().ReturnColumns.ShouldBe(["RowId"]);
                Store(command);
                return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(
                    [new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = _stored[^1].RowId }]);
            });
        gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunStreamRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, __) => _reads.Add(command))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) => Result<IEnumerable<EtlPipelineRunStreamRecord>>.Succeeded(
                _stored.OrderBy(row => row.RowId).Where(row => row.RowId > _after && !(LeavesOutPrivate(command) && _alone.Contains(row.RowId))).Take(_take).ToList()));
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(p => p.ByName(It.IsAny<string>())).Returns(gateway.Object);
        return new RunStream(gateways.Object, _settings.Object, _audiences, _time, _tracker.Object, _pipelineRuns, reach ?? RunReach.System(), NullLogger<RunStream>.Instance, _push ? _broadcaster.Object : null, _sweeps);
    }

    private void Store(IDataCommand command)
    {
        _commands.Add(command);
        if (command is InsertCommand<Dictionary<string, object?>> alone)
        {
            var values = alone.Data.ShouldHaveSingleItem();
            values["ForPersonAlone"].ShouldBe(true);
            var row = new EtlPipelineRunStreamRecord
            {
                RowId = _stored.Count + 1, PieceId = (Guid)values["PieceId"]!, TenantId = (Guid)values["TenantId"]!, ClaimRootId = (Guid)values["ClaimRootId"]!, ExecutionId = (Guid)values["ExecutionId"]!,
                PersonId = (Guid)values["PersonId"]!, Kind = (string)values["Kind"]!, StepName = (string?)values["StepName"], Text = (string?)values["Text"], CreatedAt = (DateTimeOffset)values["CreatedAt"]!,
            };
            _stored.Add(row);
            _alone.Add(row.RowId);
            return;
        }

        if (command is not InsertCommand<EtlPipelineRunStreamRecord> insert)
            return;

        foreach (var row in insert.Data)
        {
            row.RowId = _stored.Count + 1;
            _stored.Add(row);
        }
    }

    // The fake store answers what the query asked for, which the test states: the rows after this sequence, at most this many.
    private long _after;

    // The pieces that were written for the person alone, by their sequence.
    private readonly HashSet<long> _alone = [];

    private static bool LeavesOutPrivate(IDataCommand command) => command is IQueryCommand { Filter.Root: FilterGroup group }
        && group.Nodes.OfType<FilterCondition>().Any(term => term.PropertyName == "ForPersonAlone" && Equals(term.Value, false));

    private int _take = int.MaxValue;

    private static FlowRunIdentity Run(Guid execution, Guid? person, Guid? continues = null) =>
        new(execution, Tenant, ["etl-runner"]) { PersonId = person, ContinuesRun = continues };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonOfAnotherTenantWritesAndReadsNoPiece()
    {
        var theirs = Sut(RunReach.Person(Other));

        (await theirs.Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await theirs.ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        _commands.ShouldBeEmpty();
        _reads.ShouldBeEmpty();

        var own = Sut(RunReach.Person(Tenant));
        (await own.Write(Run(First, Person), RunStreamKinds.Text, "answer", "Hello", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await own.ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldHaveSingleItem().Text.ShouldBe("Hello");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheOldPiecesAStepRemovesAreOfTheRunsTenantOnly()
    {
        await Sut().Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken);

        var removed = _commands[0].ShouldBeOfType<DeleteCommand>();
        var terms = removed.Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>().Nodes.OfType<FilterCondition>().ToList();
        terms.ShouldContain(term => term.PropertyName == "TenantId" && Equals(term.Value, Tenant));
        terms.ShouldContain(term => term.PropertyName == "CreatedAt");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APieceIsWrittenForThePersonTheRunActsAsUnderTheFirstRunOfItsChain()
    {
        var written = await Sut().Write(Run(Second, Person, continues: First), RunStreamKinds.Text, "answer", "Hello", TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        var row = _stored.ShouldHaveSingleItem();
        row.PersonId.ShouldBe(Person);
        row.ClaimRootId.ShouldBe(First);
        row.ExecutionId.ShouldBe(Second);
        row.Text.ShouldBe("Hello");
        row.CreatedAt.ShouldBe(_time.GetUtcNow());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AWrittenPieceIsPushedToItsPersonWithTheSequenceTheTableGaveIt()
    {
        _push = true;
        PipelineRunPieceUpdate? pushed = null;
        _broadcaster.Setup(b => b.BroadcastRunPiece(It.IsAny<PipelineRunPieceUpdate>(), It.IsAny<CancellationToken>())).Callback<PipelineRunPieceUpdate, CancellationToken>((piece, _) => pushed = piece).Returns(Task.CompletedTask);

        var written = await Sut().Write(Run(Second, Person, continues: First), RunStreamKinds.StepEnded, "send", "Succeeded", TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        var update = pushed.ShouldNotBeNull();
        update.PersonId.ShouldBe(Person);
        update.ClaimRootId.ShouldBe(First);
        update.Sequence.ShouldBe(_stored.Single().RowId);
        update.Kind.ShouldBe(RunStreamKinds.StepEnded);
        update.Text.ShouldBe("Succeeded");
        _commands.ShouldHaveSingleItem().ShouldBeOfType<InsertCommand<EtlPipelineRunStreamRecord>>();
        _reads.ShouldBeEmpty("the insert answers the sequence, so nothing is read back");
    }

    private static readonly Guid Follower = Guid.Parse("88888888-0000-0000-0000-000000000008");

    private List<PipelineRunPieceUpdate> Pushed()
    {
        _push = true;
        var pushed = new List<PipelineRunPieceUpdate>();
        _broadcaster.Setup(b => b.BroadcastRunPiece(It.IsAny<PipelineRunPieceUpdate>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineRunPieceUpdate, CancellationToken>((piece, _) => pushed.Add(piece)).Returns(Task.CompletedTask);
        return pushed;
    }

    private Mock<IRunAudience> Audience(Func<Result<IReadOnlyCollection<Guid>>> followers)
    {
        var audience = new Mock<IRunAudience>();
        audience.Setup(a => a.Followers(Tenant, First, It.IsAny<CancellationToken>())).ReturnsAsync(followers);
        audience.Setup(a => a.MayFollow(Follower, Tenant, First, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));
        _audiences.Add(audience.Object);
        return audience;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task WhoeverFollowsGetsThePieceWithTheSameSequenceAndSomebodyTakenOutGetsNoNextOne()
    {
        var pushed = Pushed();
        IReadOnlyCollection<Guid> following = [Follower, Person];
        Audience(() => Result<IReadOnlyCollection<Guid>>.Succeeded(following));

        await Sut().Write(Run(First, Person), RunStreamKinds.Text, null, "one", TestContext.Current.CancellationToken);
        following = [];
        await Sut().Write(Run(First, Person), RunStreamKinds.Text, null, "two", TestContext.Current.CancellationToken);

        pushed.Select(piece => piece.Sequence).ShouldBe([1, 2]);
        pushed[0].Followers.ShouldBe([Follower], "the person is named once, as the person");
        pushed[1].Followers.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAudienceThatCannotBeReadLetsNobodyButThePersonFollow()
    {
        var pushed = Pushed();
        Audience(() => Failure.From(new GenericMessage("the members could not be read")));

        (await Sut().Write(Run(First, Person), RunStreamKinds.Text, null, "one", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        pushed.ShouldHaveSingleItem().Followers.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APieceForThePersonAloneReachesNobodyElseLiveOrOnALaterRead()
    {
        var pushed = Pushed();
        var audience = Audience(() => Result<IReadOnlyCollection<Guid>>.Succeeded([Follower]));
        var sut = Sut();
        await sut.Write(Run(First, Person), RunStreamKinds.Text, null, "for all", TestContext.Current.CancellationToken);
        await sut.WriteForPersonAlone(Run(First, Person), RunStreamKinds.Text, null, "private", TestContext.Current.CancellationToken);
        await sut.Write(Run(First, Person), RunStreamKinds.Text, null, "for all again", TestContext.Current.CancellationToken);

        var own = await sut.ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken);
        var followers = await sut.ReadAfter(Tenant, Follower, First, 0, null, TestContext.Current.CancellationToken);

        pushed.Select(piece => piece.Followers.Count).ShouldBe([1, 0, 1]);
        own.ShouldHaveSucceeded().Select(piece => piece.Text).ShouldBe(["for all", "private", "for all again"]);
        followers.ShouldHaveSucceeded().Select(piece => piece.Text).ShouldBe(["for all", "for all again"]);
        followers.ShouldHaveSucceeded().Select(piece => piece.Sequence).ShouldBe([1, 3]);
        audience.Verify(a => a.Followers(Tenant, First, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APageOfPrivatePiecesDoesNotEndTheStreamForSomebodyElse()
    {
        Audience(() => Result<IReadOnlyCollection<Guid>>.Succeeded([]));
        var sut = Sut();
        foreach (var text in new[] { "private 1", "private 2" })
            await sut.WriteForPersonAlone(Run(First, Person), RunStreamKinds.Text, null, text, TestContext.Current.CancellationToken);
        await sut.Write(Run(First, Person), RunStreamKinds.Text, null, "for all", TestContext.Current.CancellationToken);

        _take = 2;
        var read = await sut.ReadAfter(Tenant, Follower, First, 0, null, TestContext.Current.CancellationToken);

        read.ShouldHaveSucceeded().ShouldHaveSingleItem().Text.ShouldBe("for all");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ManyStepsInAMinuteRemoveATenantsOldPiecesOnce()
    {
        _sweeps = new RunStreamSweeps(_time);
        for (var step = 0; step < 10; step++)
            await Sut().Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken);

        _commands.OfType<DeleteCommand>().Count().ShouldBe(1);
        _commands.OfType<InsertCommand<EtlPipelineRunStreamRecord>>().Count().ShouldBe(10);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APieceWrittenFromAnyScopeOfTheHostJoinsTheRunsQueueAndAReadWaitsForIt()
    {
        var queues = new RunPieceQueues();
        var host = new Mock<IRunPieceFailures>(MockBehavior.Strict);
        QueuedRunStream Scope() => new(Sut(), queues, host.Object);
        await using var opened = Scope().Open(First, new RunPieceQueueSettings(100, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1)));
        opened.ShouldNotBeNull();

        for (var piece = 0; piece < 20; piece++)
            (await Scope().Write(Run(First, Person), RunStreamKinds.Text, null, $"{piece}", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        var read = await Scope().ReadAfter(Tenant, Person, First, 0, 100, TestContext.Current.CancellationToken);

        read.ShouldHaveSucceeded().Select(piece => piece.Text).ShouldBe(Enumerable.Range(0, 20).Select(piece => $"{piece}"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AHostThatAnswersForNoFailedPieceOpensNoQueueAndWritesEachPieceAtOnce()
    {
        var stream = new QueuedRunStream(Sut(), new RunPieceQueues());

        stream.Open(First, new RunPieceQueueSettings(100, TimeSpan.FromSeconds(30), null)).ShouldBeNull();
        await stream.Write(Run(First, Person), RunStreamKinds.Text, null, "a", TestContext.Current.CancellationToken);

        _stored.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASweepThatFailedIsTriedByTheNextStep()
    {
        _sweeps = new RunStreamSweeps(_time);
        _sweepFails = true;
        await Sut().Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken);
        _sweepFails = false;
        await Sut().Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken);

        _commands.OfType<DeleteCommand>().Count().ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunThatActsAsNoPersonPushesNothingEither()
    {
        _push = true;

        await Sut().Write(Run(First, null), RunStreamKinds.Text, null, "Hello", TestContext.Current.CancellationToken);

        _broadcaster.Verify(b => b.BroadcastRunPiece(It.IsAny<PipelineRunPieceUpdate>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunThatActsAsNoPersonWritesNothingBecauseNobodyFollowsIt()
    {
        var written = await Sut().Write(Run(First, null), RunStreamKinds.Text, "answer", "Hello", TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _commands.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APieceIsNotWrittenWhileTheRetentionIsNotSet()
    {
        SettingMissing(SettingDefinitions.RunStreamRetentionSeconds);

        var written = await Sut().Write(Run(First, Person), RunStreamKinds.Text, null, "Hello", TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.RunStreamRetentionSeconds);
        _commands.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStepStartingSweepsThePiecesPastTheRetentionBeforeItWrites()
    {
        await Sut().Write(Run(First, Person), RunStreamKinds.StepStarted, "step", null, TestContext.Current.CancellationToken);

        _commands.Count.ShouldBe(2);
        _commands[0].ShouldBeOfType<DeleteCommand>();
        _commands[1].ShouldBeOfType<InsertCommand<EtlPipelineRunStreamRecord>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadAfterASequenceAnswersThePiecesThatFollowItInOrderAndAtMostThePageSize()
    {
        var sut = Sut();
        foreach (var text in new[] { "a", "b", "c" })
        {
            await sut.Write(Run(First, Person), RunStreamKinds.Text, null, text, TestContext.Current.CancellationToken);
        }

        _after = 0;
        _take = 2;
        var firstPage = await sut.ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken);
        _after = firstPage.ShouldHaveSucceeded()!.Last().Sequence;
        _take = 2;
        var secondPage = await sut.ReadAfter(Tenant, Person, First, firstPage.ShouldHaveSucceeded()!.Last().Sequence, null, TestContext.Current.CancellationToken);

        firstPage.ShouldHaveSucceeded()!.Select(piece => piece.Text).ShouldBe(["a", "b"]);
        secondPage.ShouldHaveSucceeded()!.Select(piece => piece.Text).ShouldBe(["c"], "nothing repeated, nothing lost");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnotherPersonIsRefusedThePiecesAndGetsNone()
    {
        var sut = Sut();
        await sut.Write(Run(First, Person), RunStreamKinds.Text, null, "private", TestContext.Current.CancellationToken);

        var read = await sut.ReadAfter(Tenant, Other, First, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldHaveSingleItem().Code.ShouldBe("PIPERUNSTREAM-40850");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonTheHostsAudienceNamesMayFollowAndAnAudienceThatCannotAnswerIsNotAYes()
    {
        var audience = new Mock<IRunAudience>();
        audience.Setup(a => a.MayFollow(Other, Tenant, First, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));
        var broken = new Mock<IRunAudience>();
        broken.Setup(a => a.MayFollow(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the audience store is down")));
        _audiences.Add(broken.Object);
        var withoutOne = Sut();
        await withoutOne.Write(Run(First, Person), RunStreamKinds.Text, null, "shared", TestContext.Current.CancellationToken);
        (await withoutOne.ReadAfter(Tenant, Other, First, 0, null, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        // The stream takes the host's audiences when it is made, so the one that says yes is there only for a stream made after it was added.
        _audiences.Add(audience.Object);
        var read = await Sut().ReadAfter(Tenant, Other, First, 0, null, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldHaveSingleItem().Text.ShouldBe("shared");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheStreamIsNotReadWhileThePageSizeIsNotSet()
    {
        SettingMissing(SettingDefinitions.RunStreamPageSize);

        var read = await Sut().ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.RunStreamPageSize);
    }

    private static object? ClaimRootAsked(IDataCommand read) =>
        read.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>()
            .Nodes.OfType<FilterCondition>().Single(condition => condition.PropertyName == "ClaimRootId").Value;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8038")]
    public async Task AChainOfTwoRestartsReadByEachOfItsThreeIdsAsksForTheFirstRunsPiecesAndAnswersThemAll()
    {
        var third = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");
        // A restart states the run it restarts, not the first of the chain, and the store gives the value back as a JSON element.
        Item(third, restarts: JsonSerializer.SerializeToElement(Second));
        var sut = Sut();
        await sut.Write(Run(First, Person), RunStreamKinds.Text, null, "a", TestContext.Current.CancellationToken);
        await sut.Write(Run(Second, Person, continues: First), RunStreamKinds.Text, null, "b", TestContext.Current.CancellationToken);

        foreach (var id in new[] { First, Second, third })
        {
            _reads.Clear();

            var read = await sut.ReadAfter(Tenant, Person, id, 0, null, TestContext.Current.CancellationToken);

            read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
            readValue!.Select(piece => piece.Text).ShouldBe(["a", "b"]);
            ClaimRootAsked(_reads.ShouldHaveSingleItem()).ShouldBe(First, $"asked by {id}");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8038")]
    public async Task ARunThatHasWrittenNothingAnswersNoPiecesAndIsNotRefused()
    {
        var read = await Sut().ReadAfter(Tenant, Person, First, 0, null, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8038")]
    public async Task ARunTheTrackerDoesNotFindIsRefusedAsNotFoundAndNoPieceIsRead()
    {
        var unknown = Guid.NewGuid();
        _tracker.Setup(t => t.GetItem(unknown, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(OperationsLog<RunStreamTests>.ExecutionItemNotFound(NullLogger<RunStreamTests>.Instance, unknown)));

        var read = await Sut().ReadAfter(Tenant, Person, unknown, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldHaveSingleItem().Code.ShouldBe("OPERATIONS-31000");
        _reads.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunOfAnotherTenantAnswersTheSameNotFoundAsARunThatDoesNotExist()
    {
        var elsewhere = Guid.NewGuid();
        Item(elsewhere, tenant: Guid.NewGuid());

        var read = await Sut().ReadAfter(Tenant, Person, elsewhere, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldHaveSingleItem().Code.ShouldBe("OPERATIONS-31000");
        _reads.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8038")]
    public async Task ARunThatCannotBeReadAnswersTheReadsFailureAndNoPieceIsRead()
    {
        var run = Guid.NewGuid();
        _tracker.Setup(t => t.GetItem(run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(RunStreamLog<RunStreamTests>.NotRead(NullLogger<RunStreamTests>.Instance, run, "the database is away")));

        var read = await Sut().ReadAfter(Tenant, Person, run, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldHaveSingleItem().Code.ShouldBe("PIPERUNSTREAM-70854");
        _reads.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "FDW8038")]
    [InlineData("not-an-id")]
    [InlineData("aaaaaaaa-0000-0000-0000-000000000009")]
    public async Task AChainThatCannotBeFollowedBackIsACodedFailureAndNoRunIsTakenAsTheFirst(string restarts)
    {
        // The second case states itself, a loop.
        var looping = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000009");
        Item(looping, restarts: restarts);

        var read = await Sut().ReadAfter(Tenant, Person, looping, 0, null, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldHaveSingleItem().Code.ShouldBe("PIPERUNSTREAM-60857");
        _reads.ShouldBeEmpty();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
