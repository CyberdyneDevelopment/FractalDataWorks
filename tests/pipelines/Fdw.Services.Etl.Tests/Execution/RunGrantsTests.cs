using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The stored grants of runs (FDW-6144): the person is the caller and nobody a request states, a grant must allow something and end later than now, a grant that has ended or was revoked allows nothing, and a
/// grant is read back whole from the rows the configuration save path wrote.
/// </summary>
public sealed class RunGrantsTests
{
    private static readonly Guid Person = Guid.Parse("77777777-0000-0000-0000-000000000007");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly List<RunGrantRecord> _grants = [];
    private readonly List<RunGrantPermissionRecord> _permissions = [];
    private readonly List<IDataCommand> _writes = [];
    private bool _readFails;
    private bool _permissionWriteIsCancelled;
    private Type? _refusedWrite;
    private int _commits;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private RunGrants Sut(bool caller = true, bool person = true)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<RunGrantRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _readFails
                ? Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "STORE-71000"))
                : Result<IEnumerable<RunGrantRecord>>.Succeeded(_grants.Where(row => row.IsCurrent).ToList()));
        gateway
            .Setup(g => g.Execute<IEnumerable<RunGrantPermissionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IEnumerable<RunGrantPermissionRecord>>.Succeeded(_permissions.Where(row => row.IsCurrent && !row.IsDeleted).ToList()));
        gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) =>
            {
                _writes.Add(command);
                if (_refusedWrite == command.GetType())
                {
                    return (Result<ConfigurationWriteResult>)Failure.From(new GenericMessage(MessageSeverity.Error, "the write was refused", "STORE-71001"));
                }

                if (command is ConfigurationRetireCommand retire)
                {
                    foreach (var row in _grants.Where(row => row.Id.Equals(retire.KeyValues[0])))
                    {
                        row.IsDeleted = true;
                    }
                }

                return Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], new Dictionary<string, object?>()));
            });
        // The transaction a grant is written in: what it wrote is there after its commit and not before.
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            var pending = new List<IDataCommand>();
            var transaction = new Mock<IDataGatewayTransaction>();
            transaction.Setup(t => t.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) =>
                {
                    _writes.Add(command);
                    if (_permissionWriteIsCancelled && command is InsertCommand<RunGrantPermissionRecord>)
                    {
                        return (Result<int>)Cancelled.From(new GenericMessage("the write was cancelled"));
                    }

                    if (_refusedWrite == command.GetType())
                    {
                        return (Result<int>)Failure.From(new GenericMessage(MessageSeverity.Error, "the write was refused", "STORE-71001"));
                    }

                    pending.Add(command);
                    return Result<int>.Succeeded(1);
                });
            transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            {
                _commits++;
                _permissions.AddRange(pending.OfType<InsertCommand<RunGrantPermissionRecord>>().SelectMany(insert => insert.Data));
                _grants.AddRange(pending.OfType<InsertCommand<RunGrantRecord>>().SelectMany(insert => insert.Data));
                return Result.Succeeded();
            });
            return Result<IDataGatewayTransaction>.Succeeded(transaction.Object);
        });
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));

        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.IsAuthenticated).Returns(person);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.UserId).Returns(Person.ToString("D"));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller ? context.Object : null);
        return new RunGrants(gateways.Object, accessor.Object, new FixedClock(Now), NullLogger<RunGrants>.Instance);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheCallerIsThePersonOfTheGrantAndNothingElseCanStateOne()
    {
        var issued = await Sut().Issue(["pipelines:execute"], Now.AddDays(7), TestContext.Current.CancellationToken);

        issued.HasSucceeded(out var issuedValue).ShouldBeTrue(issued.CurrentMessage);
        issuedValue.ShouldNotBeNull().PersonId.ShouldBe(Person);
        _grants.ShouldHaveSingleItem().PersonId.ShouldBe(Person);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerThatIsNoPersonCannotGiveAGrantAndNothingIsWritten()
    {
        (await Sut(caller: false).Issue(["pipelines:execute"], Now.AddDays(7), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Sut(person: false).Issue(["pipelines:execute"], Now.AddDays(7), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantThatEndsNowOrBeforeIsRefusedAndNothingIsWritten()
    {
        (await Sut().Issue(["pipelines:execute"], Now, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Sut().Issue(["pipelines:execute"], Now.AddSeconds(-1), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantThatAllowsNothingIsRefusedAndNothingIsWritten()
    {
        (await Sut().Issue([], Now.AddDays(1), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Sut().Issue([" ", string.Empty], Now.AddDays(1), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task IssuingWritesEachPermissionOnceAndTheGrantInOneTransaction()
    {
        var issued = await Sut().Issue(["pipelines:execute", "PIPELINES:EXECUTE", " data:read "], Now.AddDays(1), TestContext.Current.CancellationToken);

        issued.HasSucceeded(out var issuedValue).ShouldBeTrue(issued.CurrentMessage);
        issuedValue.ShouldNotBeNull().Permissions.ShouldBe(["pipelines:execute", "data:read"]);
        _writes.Count.ShouldBe(2);
        _writes[0].ShouldBeOfType<InsertCommand<RunGrantPermissionRecord>>().Data.Select(row => row.Permission).ShouldBe(["pipelines:execute", "data:read"]);
        _writes[1].ShouldBeOfType<InsertCommand<RunGrantRecord>>().Data.ShouldHaveSingleItem().Id.ShouldBe(issuedValue.Id);
        _commits.ShouldBe(1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(260)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task AGrantTakesTheSameCommandsHoweverManyPermissionsItAllows(int permissions)
    {
        var issued = await Sut().Issue([.. Enumerable.Range(0, permissions).Select(number => $"area{number}:read")], Now.AddDays(1), TestContext.Current.CancellationToken);

        issued.IsSuccess.ShouldBeTrue(issued.CurrentMessage);
        _writes.Count.ShouldBe(2);
        _permissions.Count.ShouldBe(permissions);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AWriteThatFailsLeavesNothingOfTheGrant()
    {
        _refusedWrite = typeof(InsertCommand<RunGrantRecord>);

        (await Sut().Issue(["pipelines:execute"], Now.AddDays(1), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _commits.ShouldBe(0);
        _grants.ShouldBeEmpty();
        _permissions.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACancelledPermissionWriteIsACancelAndNoGrantIsWritten()
    {
        _permissionWriteIsCancelled = true;

        var issued = await Sut().Issue(["pipelines:execute", "data:read"], Now.AddDays(1), TestContext.Current.CancellationToken);

        issued.IsCancelled.ShouldBeTrue(issued.CurrentMessage);
        _writes.ShouldHaveSingleItem().ShouldBeOfType<InsertCommand<RunGrantPermissionRecord>>();
        _commits.ShouldBe(0);
        _grants.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(InsertCommand<RunGrantPermissionRecord>))]
    [InlineData(typeof(InsertCommand<RunGrantRecord>))]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantThatCannotBeWrittenKeepsItsOwnCodeBeforeTheStores(Type refused)
    {
        _refusedWrite = refused;

        var issued = await Sut().Issue(["pipelines:execute"], Now.AddDays(1), TestContext.Current.CancellationToken);

        issued.IsFailure.ShouldBeTrue();
        issued.Messages.Select(message => message.Code).ShouldBe(["RUNGRANT-71298", "STORE-71001"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantThatCannotBeRevokedKeepsItsOwnCodeBeforeTheStores()
    {
        var sut = Sut();
        var issued = await sut.Issue(["pipelines:execute"], Now.AddDays(1), TestContext.Current.CancellationToken);
        _refusedWrite = typeof(ConfigurationRetireCommand);

        var revoked = await sut.Revoke(issued.ShouldHaveSucceeded()!.Id, TestContext.Current.CancellationToken);

        revoked.IsFailure.ShouldBeTrue();
        revoked.Messages.Select(message => message.Code).ShouldBe(["RUNGRANT-71298", "STORE-71001"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantIsReadBackWithItsPermissionsAndEndsWhenItsTimeComes()
    {
        var sut = Sut();
        var issued = await sut.Issue(["pipelines:execute", "data:read"], Now.AddDays(1), TestContext.Current.CancellationToken);

        var read = await sut.Read(issued.ShouldHaveSucceeded()!.Id, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var grant = read.ShouldHaveSucceeded().ShouldNotBeNull();
        grant.Permissions.ShouldBe(["pipelines:execute", "data:read"], ignoreOrder: true);
        grant.HasEnded(Now.AddHours(23)).ShouldBeFalse();
        grant.HasEnded(Now.AddDays(1)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARevokedGrantIsStillReadAndHasEnded()
    {
        var sut = Sut();
        var issued = await sut.Issue(["pipelines:execute"], Now.AddDays(1), TestContext.Current.CancellationToken);

        (await sut.Revoke(issued.ShouldHaveSucceeded()!.Id, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writes.Last().ShouldBeOfType<ConfigurationRetireCommand>();
        var read = await sut.Read(issued.ShouldHaveSucceeded().Id, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldNotBeNull().IsRevoked.ShouldBeTrue();
        read.ShouldHaveSucceeded().ShouldNotBeNull().HasEnded(Now).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task AGrantThatIsNotThereIsNotFoundAndRevokingItWritesNothing()
    {
        var sut = Sut();

        (await sut.Read(Guid.NewGuid(), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await sut.Revoke(Guid.NewGuid(), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _writes.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantThatCannotBeReadIsAFailureAndNeverAnAnswer()
    {
        _readFails = true;

        var read = await Sut().Read(Guid.NewGuid(), TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.Select(message => message.Code).ShouldBe(["RUNGRANT-71297", "STORE-71000"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AGrantNamesWhatARunWouldHoldThatItDoesNotAllow()
    {
        var grant = new RunGrant { Permissions = ["pipelines:execute", "data:read"] };

        grant.NotAllowed(["DATA:READ", "pipelines:execute"]).ShouldBeEmpty();
        grant.NotAllowed(["data:write", "data:write", "data:read"]).ShouldBe(["data:write"]);
    }
}
