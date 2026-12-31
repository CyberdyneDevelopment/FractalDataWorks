using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution.Claims;

/// <summary>
/// FDW-6939 (slice 3 of FDW-6141): the hold on a key (one conversation) is two OpsDb procedures called through the data gateway, etl.PlaceKeyHold and etl.ReleaseKeyHold, and nothing else. The key is the
/// stated key the claim builds (the tenant's id, a colon, the key), so the hold and the claim meet on one text. A place on a key that is held is a coded refusal naming who holds it; a release of a key that
/// is not held is a coded refusal; a hold with no reason is refused before the procedure is called.
/// </summary>
public sealed class PipelineKeyHoldServiceTests
{
    private const string Connection = "OpsDb";
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Person = Guid.Parse("55555555-0000-0000-0000-000000000005");
    private static readonly Guid Other = Guid.Parse("66666666-0000-0000-0000-000000000006");
    private static readonly Guid Run = Guid.Parse("33333333-0000-0000-0000-000000000003");

    private readonly Mock<IDataGateway> _gateway = new(MockBehavior.Strict);
    private IDataCommand? _sent;
    private IDataCommand? _runs;
    private DataStoreTarget? _target;

    private PipelineKeyHoldService Sut(string? connection = Connection, RunTenantReach? reach = null) =>
        new(_gateway.Object, connection, new PipelineRunClaimSettings(60, 20, 5, 30000), reach ?? RunReach.System(), NullLogger<PipelineKeyHoldService>.Instance);

    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] values) =>
        values.ToDictionary(v => v.Column, v => v.Value, StringComparer.OrdinalIgnoreCase);

    private void Answers(params Dictionary<string, object?>[] rows) =>
        _gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) =>
            {
                _sent = command;
                _target = target;
            })
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(rows));

    // The read of which of the promoted runs are the tenant's.
    private void RunsOfTheTenant(Result<IEnumerable<EtlPipelineExecutionRecord>> answer) =>
        _gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineExecutionRecord>>(It.IsAny<IDataCommand>(), new DataStoreTarget(Connection, "etl", "PipelineExecution"), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _runs = command)
            .ReturnsAsync(answer);

    // The two reads of a list: the page of rows, and the count of the tenant's holds.
    private void Stand(int total, params EtlPipelineKeyHoldRecord[] rows)
    {
        _gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) =>
            {
                _sent = command;
                _target = target;
            })
            .ReturnsAsync(Result<IEnumerable<EtlPipelineKeyHoldRecord>>.Succeeded(rows));
        _gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([Row(("Total", total))]));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonOfAnotherTenantPlacesReleasesAndListsNoHold()
    {
        var theirs = Sut(reach: RunReach.Person(Guid.NewGuid()));

        (await theirs.Place(Tenant, "chat-9", Person, "waiting", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await theirs.Release(Tenant, "chat-9", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await theirs.List(Tenant, 0, 10, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        _gateway.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonListsTheHoldsOfTheirOwnTenant()
    {
        Stand(0);

        (await Sut(reach: RunReach.Person(Tenant)).List(Tenant, 0, 10, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task AListReadsAPageOfTheTenantsHoldsOldestFirstAndAnswersEachKeyAsAPipelineStatesIt()
    {
        var at = DateTimeOffset.Parse("2026-11-26T12:00:00+00:00");
        Stand(3, new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = $"{Tenant:D}:chat-9", HeldBy = Person, HeldAt = at, Reason = "waiting" });

        var listed = await Sut().List(Tenant, 2, 1, TestContext.Current.CancellationToken);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue(listed.CurrentMessage);
        listedValue.ShouldNotBeNull().Total.ShouldBe(3);
        listedValue.Holds.ShouldHaveSingleItem().ShouldBe(new PipelineKeyStandingHold("chat-9", Person, at, "waiting"));
        _target.ShouldBe(new DataStoreTarget(Connection, "etl", "PipelineKeyHold"));
        var query = _sent.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull();
        var tenant = query.Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterCondition>();
        tenant.PropertyName.ShouldBe("TenantId");
        tenant.Value.ShouldBe(Tenant);
        query.Ordering.ShouldNotBeNull().OrderedFields.Select(field => field.PropertyName).ShouldBe(["HeldAt", "ClaimKey"]);
        query.Paging.ShouldNotBeNull().Skip.ShouldBe(2);
        query.Paging.Take.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoredKeyThatIsNotTheTenantsIsACodedFailureAndNoKeyIsAssumed()
    {
        Stand(1, new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = $"{Other:D}:chat-9", HeldBy = Person, HeldAt = DateTimeOffset.UtcNow, Reason = "waiting" });

        var listed = await Sut().List(Tenant, 0, 10, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        listed.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60882");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task AListOnAHostThatNamesNoOperationalConnectionIsRefusedBeforeAnythingIsRead()
    {
        var listed = await Sut(connection: null).List(Tenant, 0, 10, TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        listed.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60865");
        _gateway.VerifyNoOtherCalls();
    }

    // The one read of the holds that stand on keys.
    private void Held(Result<IEnumerable<EtlPipelineKeyHoldRecord>> answered) =>
        _gateway
            .Setup(g => g.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) =>
            {
                _sent = command;
                _target = target;
            })
            .ReturnsAsync(answered);

    private void Held(params EtlPipelineKeyHoldRecord[] rows) => Held(Result<IEnumerable<EtlPipelineKeyHoldRecord>>.Succeeded(rows));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TheHoldsOnSeveralKeysOfSeveralTenantsAreOneReadAndAKeyThatIsNotHeldHasNoEntry()
    {
        var at = DateTimeOffset.Parse("2026-11-26T12:00:00+00:00");
        Held(new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = $"{Tenant:D}:Chat-9", HeldBy = Person, HeldAt = at, Reason = "waiting" });
        PipelineTenantKey[] asked = [new(Tenant, "chat-9"), new(Tenant, "chat-10"), new(Other, "chat-9")];

        var standing = await Sut().Standing(asked, TestContext.Current.CancellationToken);

        standing.HasSucceeded(out var standingValue).ShouldBeTrue(standing.CurrentMessage);
        var held = standingValue.ShouldNotBeNull().ShouldHaveSingleItem();
        held.Key.ShouldBe(new PipelineTenantKey(Tenant, "chat-9"));
        held.Value.ShouldBe(new PipelineKeyStandingHold("Chat-9", Person, at, "waiting"), "the database compares keys without regard to case, and the hold keeps the text it was placed with");
        _target.ShouldBe(new DataStoreTarget(Connection, "etl", "PipelineKeyHold"));
        var filters = _sent.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>().Nodes.Cast<FilterCondition>().ToArray();
        filters.Select(filter => filter.PropertyName).ShouldBe(["TenantId", "ClaimKey"]);
        filters[0].Value.ShouldBeAssignableTo<IEnumerable<Guid>>().ShouldBe([Tenant, Other]);
        filters[1].Value.ShouldBeAssignableTo<IEnumerable<string>>().ShouldBe([$"{Tenant:D}:chat-9", $"{Tenant:D}:chat-10", $"{Other:D}:chat-9"]);
        _gateway.Verify(g => g.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // 363 characters, with the tenant's id and the colon, are the 400 the column holds; past that the database stores the first 400 (FDW-8087).
    [Theory]
    [InlineData(363)]
    [InlineData(364)]
    [InlineData(900)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AKeyAsLongAsTheColumnOrLongerIsAskedForByItsStoredFormAndIsToldOfItsHold(int length)
    {
        var key = new string('k', length);
        var stored = $"{Tenant:D}:{key}"[..400];
        Held(new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = stored, HeldBy = Person, HeldAt = DateTimeOffset.UtcNow, Reason = "waiting" });

        var standing = await Sut().Standing([new PipelineTenantKey(Tenant, key)], TestContext.Current.CancellationToken);

        standing.HasSucceeded(out var standingValue).ShouldBeTrue(standing.CurrentMessage);
        var held = standingValue.ShouldNotBeNull().ShouldHaveSingleItem();
        held.Key.ShouldBe(new PipelineTenantKey(Tenant, key));
        held.Value.Key.ShouldBe(new string('k', 363), "the hold carries the text as it is stored");
        var filters = _sent.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>().Nodes.Cast<FilterCondition>().ToArray();
        filters[1].Value.ShouldBeAssignableTo<IEnumerable<string>>().ShouldBe([stored]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoKeysThatShareTheirStoredFormAreBothToldOfTheOneHold()
    {
        var shared = new string('k', 363);
        Held(new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = $"{Tenant:D}:{shared}", HeldBy = Person, HeldAt = DateTimeOffset.UtcNow, Reason = "waiting" });
        PipelineTenantKey[] asked = [new(Tenant, shared + "-a"), new(Tenant, shared + "-b")];

        var standing = await Sut().Standing(asked, TestContext.Current.CancellationToken);

        standing.HasSucceeded(out var standingValue).ShouldBeTrue(standing.CurrentMessage);
        standingValue.ShouldNotBeNull().Keys.ShouldBe(asked, ignoreOrder: true);
        var filters = _sent.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>().Nodes.Cast<FilterCondition>().ToArray();
        filters[1].Value.ShouldBeAssignableTo<IEnumerable<string>>().ShouldBe([$"{Tenant:D}:{shared}"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task NoKeysAskedForReadsNothing()
    {
        var standing = await Sut().Standing([], TestContext.Current.CancellationToken);

        standing.HasSucceeded(out var standingValue).ShouldBeTrue(standing.CurrentMessage);
        standingValue.ShouldNotBeNull().ShouldBeEmpty();
        _gateway.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task HoldsThatCannotBeReadAreAFailureAndNoKeyIsAnsweredAsNotHeld()
    {
        Held(Failure.From(PipelineRunClaimLog<PipelineKeyHoldServiceTests>.HoldsNotRead(NullLogger<PipelineKeyHoldServiceTests>.Instance, "the database is away")));

        var standing = await Sut().Standing([new PipelineTenantKey(Tenant, "chat-9")], TestContext.Current.CancellationToken);

        standing.IsFailure.ShouldBeTrue();
        standing.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60881");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoredRowThatIsNoneOfTheKeysAskedForIsACodedFailureAndIsNotDropped()
    {
        Held(new EtlPipelineKeyHoldRecord { TenantId = Tenant, ClaimKey = $"{Tenant:D}:chat-11", HeldBy = Person, HeldAt = DateTimeOffset.UtcNow, Reason = "waiting" });

        var standing = await Sut().Standing([new PipelineTenantKey(Tenant, "chat-9")], TestContext.Current.CancellationToken);

        standing.IsFailure.ShouldBeTrue();
        standing.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60881");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task APlaceCallsThePlaceProcedureWithTheTenantPrefixedKeyThePersonAndTheReason()
    {
        var at = DateTimeOffset.Parse("2026-11-19T12:00:00+00:00");
        Answers(Row(("Placed", true), ("HeldBy", Person), ("HeldAt", at), ("Reason", "waiting for the person to answer")));

        var placed = await Sut().Place(Tenant, "chat-9", Person, "waiting for the person to answer", TestContext.Current.CancellationToken);

        placed.HasSucceeded(out var placedValue).ShouldBeTrue(placed.CurrentMessage);
        placedValue.ShouldBe(new PipelineKeyHold(Person, at, "waiting for the person to answer"));
        _target.ShouldBe(new DataStoreTarget(Connection, "etl", "PlaceKeyHold"));
        var call = _sent.ShouldBeAssignableTo<IExecuteProcedureCommand>().ShouldNotBeNull();
        call.Parameters["TenantId"].ShouldBe(Tenant);
        call.Parameters["ClaimKey"].ShouldBe($"{Tenant:D}:chat-9");
        call.Parameters["HeldBy"].ShouldBe(Person);
        call.Parameters["Reason"].ShouldBe("waiting for the person to answer");
        call.Parameters["LockTimeoutMilliseconds"].ShouldBe(30000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task APlaceOnAKeyThatIsHeldIsACodedRefusalNamingWhoHoldsIt()
    {
        Answers(Row(("Placed", false), ("HeldBy", Other), ("HeldAt", DateTimeOffset.UtcNow), ("Reason", "first reason")));

        var placed = await Sut().Place(Tenant, "chat-9", Person, "second reason", TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-40874");
        placed.CurrentMessage.ShouldNotBeNull().ShouldContain(Other.ToString("D"));
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task APlaceWithNoReasonIsRefusedBeforeTheProcedureIsCalled(string reason)
    {
        var placed = await Sut().Place(Tenant, "chat-9", Person, reason, TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-20876");
        _gateway.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task AReleaseCallsTheReleaseProcedureAndListsTheRunsItPromoted()
    {
        Answers(Row(("Released", true), ("HeldBy", Person)), Row(("ExecutionId", Run), ("ExecutingHost", "FdwReference.Etl.Server"), ("ExecutingSlot", "a")));
        RunsOfTheTenant(Result<IEnumerable<EtlPipelineExecutionRecord>>.Succeeded([new EtlPipelineExecutionRecord { Id = Run, TenantId = Tenant }]));

        var released = await Sut().Release(Tenant, "chat-9", TestContext.Current.CancellationToken);

        released.HasSucceeded(out var releasedValue).ShouldBeTrue(released.CurrentMessage);
        releasedValue.ShouldNotBeNull().HeldBy.ShouldBe(Person);
        releasedValue.Promoted.ShouldBe([new PipelinePromotedRun(Run, "FdwReference.Etl.Server", "a")]);
        _target.ShouldBe(new DataStoreTarget(Connection, "etl", "ReleaseKeyHold"));
        var call = _sent.ShouldBeAssignableTo<IExecuteProcedureCommand>().ShouldNotBeNull();
        call.Parameters["ClaimKey"].ShouldBe($"{Tenant:D}:chat-9");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARunOfAnotherTenantThatTheReleasePromotedIsNotListed(bool read)
    {
        var theirs = Guid.NewGuid();
        Answers(
            Row(("Released", true), ("HeldBy", Person)),
            Row(("ExecutionId", theirs), ("ExecutingHost", "other-host"), ("ExecutingSlot", null)),
            Row(("ExecutionId", Run), ("ExecutingHost", "FdwReference.Etl.Server"), ("ExecutingSlot", "a")));
        RunsOfTheTenant(read
            ? Result<IEnumerable<EtlPipelineExecutionRecord>>.Succeeded([new EtlPipelineExecutionRecord { Id = Run, TenantId = Tenant }])
            : Failure.From(PipelineRunClaimLog<PipelineKeyHoldServiceTests>.HoldsNotRead(NullLogger<PipelineKeyHoldServiceTests>.Instance, "away")));

        var released = await Sut().Release(Tenant, "chat-9", TestContext.Current.CancellationToken);

        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        released.ShouldHaveSucceeded().Promoted.Select(run => run.ExecutionId).ShouldBe(read ? [Run] : []);
        var filter = _runs.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        filter.Nodes.OfType<FilterCondition>().ShouldContain(condition => condition.PropertyName == "TenantId" && Equals(condition.Value, Tenant));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task AReleaseOfAKeyThatIsNotHeldIsACodedRefusal()
    {
        Answers(Row(("Released", false), ("HeldBy", null)));

        var released = await Sut().Release(Tenant, "chat-9", TestContext.Current.CancellationToken);

        released.IsFailure.ShouldBeTrue();
        released.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-30875");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostThatNamesNoOperationalConnectionCannotHoldOrReleaseAndNothingIsCalled()
    {
        var placed = await Sut(connection: null).Place(Tenant, "chat-9", Person, "a reason", TestContext.Current.CancellationToken);
        var released = await Sut(connection: null).Release(Tenant, "chat-9", TestContext.Current.CancellationToken);

        placed.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60865");
        released.Messages.Select(message => message.Code).ShouldContain("PIPELINERUNCLAIM-60865");
        _gateway.VerifyNoOtherCalls();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8052")]
    [InlineData("chat/9")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("50%2F9")]
    [InlineData("a b")]
    public async Task AHoldIsPlacedOnTheVeryClaimKeyARunWithThatTextClaims(string key)
    {
        // The claim of a run whose template states the key from a parameter, as the engine makes it.
        var claimed = PipelineRunClaimRequests.Of(
            new PipelineExecutionRequest
            {
                ExecutionId = Run,
                PipelineId = Guid.NewGuid(),
                PipelineName = "Chat",
                TriggerSource = "Api",
                RunRoles = ["etl-runner"],
                TenantId = Tenant,
                Parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["conversation"] = key },
            },
            PipelineRunClaim.Of(new PipelineRunIdentity(Run, Guid.NewGuid(), "Chat", Tenant), new PipelineRunLimitValues(4, 2), cap: null),
            "{{conversation}}", "Reference.Etl.Server", null, NullLogger<PipelineKeyHoldServiceTests>.Instance);
        var stated = claimed.ShouldHaveSucceeded().ShouldNotBeNull().Keys.Single(claimKey => claimKey.Type.Name == "StatedKey").ClaimKey;
        Answers(Row(("Placed", true), ("HeldBy", Person), ("HeldAt", DateTimeOffset.UtcNow), ("Reason", "waiting")));

        var placed = await Sut().Place(Tenant, key, Person, "waiting", TestContext.Current.CancellationToken);

        placed.HasSucceeded(out _).ShouldBeTrue(placed.CurrentMessage);
        stated.ShouldBe($"{Tenant:D}:{key}");
        _sent.ShouldBeAssignableTo<IExecuteProcedureCommand>().ShouldNotBeNull().Parameters["ClaimKey"].ShouldBe(stated);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "FDW8052")]
    [InlineData(400, true)]
    [InlineData(401, false)]
    public async Task AReasonLongerThanItsColumnIsRefusedBeforeTheProcedureIsCalledAndNeverCut(int length, bool accepted)
    {
        var reason = new string('r', length);
        if (accepted)
            Answers(Row(("Placed", true), ("HeldBy", Person), ("HeldAt", DateTimeOffset.UtcNow), ("Reason", reason)));

        var placed = await Sut().Place(Tenant, "chat-9", Person, reason, TestContext.Current.CancellationToken);

        placed.HasSucceeded(out _).ShouldBe(accepted, placed.CurrentMessage);
        if (accepted)
        {
            _sent.ShouldBeAssignableTo<IExecuteProcedureCommand>().ShouldNotBeNull().Parameters["Reason"].ShouldBe(reason);
            return;
        }

        var refusal = placed.Messages.ShouldHaveSingleItem();
        refusal.Code.ShouldBe("PIPELINERUNCLAIM-20881");
        refusal.Message.ShouldContain("401");
        _gateway.VerifyNoOtherCalls();
    }
}
