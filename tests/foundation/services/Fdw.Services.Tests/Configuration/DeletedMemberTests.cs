using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using TestDualConfig = Fdw.Services.Tests.Configuration.DefaultConfigurationProviderTests.TestDualConfig;
using TestRootImplementationProvider = Fdw.Services.Tests.Configuration.RecursiveCascadeSaveTests.TestRootImplementationProvider;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// The deleted members of a domain and bringing one back (FDW-9987): the restore closes the deleted version and writes the same record again under the same id, in
/// one unit. The store here answers a domain read by the read's own filter; what the SQL makes of the commands is not tested here.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DeletedMemberTests : IAsyncDisposable
{
    private static readonly Guid Kept = Guid.Parse("99870000-0000-0000-0000-000000000001");
    private static readonly Guid Gone = Guid.Parse("99870000-0000-0000-0000-000000000002");

    private readonly List<DomainConfiguration> _kept = [Domain(Kept, "Kept")];
    private readonly List<DomainConfiguration> _deleted = [Domain(Gone, "Gone")];
    private readonly List<IDataCommand> _writes = [];
    private readonly List<string?> _renames = [];
    private readonly Mock<IConfigurationGateway> _gateway = new();
    private RecordingTransaction? _unit;
    private IEnumerable<TestDualConfig> _records = [new TestDualConfig { Description = "as stored" }];
    private IGenericMessage? _closeRefusal;

    /// <summary>Disposes the last unit a test opened.</summary>
    /// <returns>A task that ends when the unit is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_unit is { } opened)
            await opened.DisposeAsync();
    }

    private static DomainConfiguration Domain(Guid id, string name) => new() { Id = id, Name = name, Domain = "TestDual", Implementation = "Default" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task OnlyTheDeletedMembersAreListedEachWithItsRecordAndNothingIsWritten()
    {
        var read = await Provider().GetDeleted(TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        var member = read.Value.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBeOfType<TestDualConfig>();
        member.Id.ShouldBe(Gone);
        member.Name.ShouldBe("Gone");
        member.Description.ShouldBe("as stored");
        _writes.ShouldBeEmpty();
        _unit.ShouldNotBeNull().RolledBack.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARestoreClosesTheDeletedVersionAndWritesTheSameRecordAgainUnderItsIdInOneUnit()
    {
        var restored = await Provider().Restore(Gone, TestContext.Current.CancellationToken);

        restored.IsSuccess.ShouldBeTrue(restored.CurrentMessage);
        _writes.Count.ShouldBe(4);
        _writes[0].ShouldBeAssignableTo<IConfigurationRetireCommand>()!.MarkDeleted.ShouldBeFalse();
        var closed = _writes[1].ShouldBeOfType<ConfigurationRetireCommand>();
        closed.MarkDeleted.ShouldBeFalse();
        closed.FieldValues.ShouldNotBeNull()["Id"].ShouldBe(Gone);
        closed.ExpectedVersion.ShouldNotBeNull()["RowId"].ShouldBe(7);
        var domain = _writes[2].ShouldBeAssignableTo<IDataCommandWithInput>()!.InputData.ShouldBeOfType<DomainConfiguration>();
        domain.Id.ShouldBe(Gone);
        domain.Name.ShouldBe("Gone");
        _writes[3].ShouldBeAssignableTo<IDataCommandWithInput>()!.InputData.ShouldBeOfType<TestDualConfig>().Description.ShouldBe("as stored");
        _unit.ShouldNotBeNull().Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberWhoseNameAnotherTookSinceIsNotRestored()
    {
        _kept.Add(Domain(Guid.NewGuid(), "Gone"));

        await ShouldRefuse(Gone, "SERVICES-40001");
    }

    [Theory]
    [InlineData("99870000-0000-0000-0000-000000000001")]
    [InlineData("99870000-0000-0000-0000-000000000003")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task AMemberThatIsNotDeletedOrNeverWasHasNothingToRestore(string id) => ShouldRefuse(Guid.Parse(id), "SERVICES-31063");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeletedMemberWithoutItsRecordFailsTheListAndTheRestore()
    {
        _records = [];

        var listed = await Provider().GetDeleted(TestContext.Current.CancellationToken);

        listed.Messages.Select(message => message.Code).ShouldContain("SERVICES-61037");
        await ShouldRefuse(Gone, "SERVICES-61037");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task ARestoreThatFindsTheVersionAlreadyClosedWritesNoRow()
    {
        _closeRefusal = new GenericMessage("another restore closed it");

        var restored = await Provider().Restore(Gone, TestContext.Current.CancellationToken);

        restored.IsFailure.ShouldBeTrue();
        _writes.ShouldAllBe(command => command is IConfigurationRetireCommand);
        _unit.ShouldNotBeNull().RolledBack.ShouldBeTrue();
        _unit.ShouldNotBeNull().Committed.ShouldBeFalse();
    }

    // A child deleted before its member was cannot be told from one deleted with it.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADomainWhoseRecordsHoldChildCollectionsOffersNoRestore()
    {
        var gateways = Gateways("TestRoot");
        var provider = new RootProvider(gateways);
        provider.Register("Default", new TestRootImplementationProvider(gateways));

        var restored = await provider.Restore(Gone, TestContext.Current.CancellationToken);

        restored.Messages.Select(message => message.Code).ShouldContain("SERVICES-61035");
        _writes.ShouldBeEmpty();
    }

    // The changed name was dropped: the change wrote the record under the name its row had when it was read.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeOfTheNameRenamesTheMember()
    {
        var changed = await Provider().Change(
            Kept,
            record =>
            {
                record.Name = "Renamed";
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);

        changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
        changed.Value.ShouldNotBeNull().Name.ShouldBe("Renamed");
        _renames.ShouldBe(["Renamed"]);
    }

    private async Task ShouldRefuse(Guid id, string code)
    {
        var restored = await Provider().Restore(id, TestContext.Current.CancellationToken);

        restored.IsFailure.ShouldBeTrue();
        restored.Messages.Select(message => message.Code).ShouldContain(code);
        _writes.ShouldBeEmpty();
        _unit.ShouldNotBeNull().RolledBack.ShouldBeTrue();
        _unit.ShouldNotBeNull().Committed.ShouldBeFalse();
    }

    private StoredChangeRefusalTests.DualProvider Provider()
    {
        var gateways = Gateways("TestDualConfig");
        var provider = new StoredChangeRefusalTests.DualProvider(gateways);
        provider.Register("Default", new StoredChangeRefusalTests.DualImplementationProvider(gateways));
        return provider;
    }

    private IConfigurationGatewayProvider Gateways(string container)
    {
        _gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(physicalKey: true, container)]);
        _gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(_unit = new RecordingTransaction(_gateway.Object)));
        _gateway.Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<DomainConfiguration>>.Success(Selected(command)));
        _gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                [.. Selected(command).Select(_ => StoredChangeRefusalTests.Row(("RowId", 7)))]));
        _gateway.Setup(g => g.Execute<IEnumerable<TestDualConfig>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<TestDualConfig>>.Success(_records));
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                _renames.Add(((command as IDataCommandWithInput)?.InputData as DomainRowRename)?.Name))
            .ReturnsAsync(GenericResult<int>.Success(1));
        _gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _writes.Add(command))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Written(command));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(_gateway.Object));
        return gateways.Object;
    }

    private IGenericResult<ConfigurationWriteResult> Written(IDataCommand command)
    {
        if (command is ConfigurationRetireCommand { ExpectedVersion: not null } && _closeRefusal is { } refusal)
            return GenericResult<ConfigurationWriteResult>.Failure(refusal);

        return GenericResult<ConfigurationWriteResult>.Success(command is IConfigurationRetireCommand
            ? new ConfigurationWriteResult([StoredChangeRefusalTests.Row(("RowId", 7))], null)
            : new ConfigurationWriteResult([], StoredChangeRefusalTests.Row(("RowId", 8))));
    }

    // The domain rows a read selects: the deleted ones only when it asks for IsDeleted = true, and those with the Id or the name it states.
    private List<DomainConfiguration> Selected(IDataCommand command)
    {
        var asked = Conditions(((IQueryCommand)command).Filter?.Root).ToList();
        var rows = asked.Any(c => string.Equals(c.PropertyName, "IsDeleted", StringComparison.Ordinal) && Equals(c.Value, true)) ? _deleted : _kept;
        return [.. rows.Where(row => asked.All(c => c.PropertyName switch
        {
            "Id" => Equals(c.Value, row.Id),
            "Name" => Equals(c.Value, row.Name),
            _ => true,
        }))];
    }

    private static IEnumerable<IFilterCondition> Conditions(IFilterNode? node)
        => node switch
        {
            IFilterCondition condition => [condition],
            FilterGroup group => group.Nodes.SelectMany(Conditions),
            _ => [],
        };

    /// <summary>A domain whose records hold child collections, and which offers a restore anyway.</summary>
    private sealed class RootProvider(IConfigurationGatewayProvider gateways)
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>(
            NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
            gateways,
            "PlatformConfiguration",
            "pipe",
            "TestRootDomain")
    {
        public Task<IGenericResult<ITestRootImplementationConfiguration>> Restore(Guid id, CancellationToken cancellationToken)
            => RestoreStored(id, cancellationToken);
    }
}
