using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
/// What a change that rereads the stored record refuses before it writes anything (FDW-8366): a member whose version cannot be stated, and
/// one that cannot be reread whole inside the unit. Each refusal has its own code, and the unit is rolled back. A read that skips the cache
/// refuses the second kind only, because it needs no version.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class StoredChangeRefusalTests
{
    private static readonly Guid Member = Guid.Parse("83660000-0000-0000-0000-000000000001");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task AContainerThatDeclaresNoPhysicalKeyIsRefused()
        => ShouldBeRefused(gateways => new ChangingProvider(gateways), physicalKey: false, Row(("RowId", 7)), "SERVICES-31008");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task ARowWithoutItsPhysicalKeyFieldIsRefused()
        => ShouldBeRefused(gateways => new ChangingProvider(gateways), physicalKey: true, Row(("Name", "Root")), "SERVICES-61034");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task ARowWhosePhysicalKeyIsNullIsRefused()
        => ShouldBeRefused(gateways => new ChangingProvider(gateways), physicalKey: true, Row(("RowId", null)), "SERVICES-61034");

    // The children are read through the gateway, so they could be old, and a save would write them back.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task ARecordThatHoldsChildCollectionsIsRefused()
        => ShouldBeRefused(gateways => new ChangingProvider(gateways), physicalKey: true, Row(("RowId", 7)), "SERVICES-61035");

    // Its records are filled from another store, which a read in the unit does not do, so a save would write them half empty.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task AProviderThatFillsItsRecordsIsRefused()
        => ShouldBeRefused(gateways => new FillingProvider(gateways), physicalKey: true, Row(("RowId", 7)), "SERVICES-61036");

    // No Physical key is declared and the row has no value for one: a change is refused for that, and this read is not asked for it.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task AReadThatSkipsTheCacheNeedsNoVersionAndStillRefusesChildCollections()
        => ShouldBeRefused(gateways => new ChangingProvider(gateways), physicalKey: false, Row(("Name", "Root")), "SERVICES-61035", readOnly: true);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task AReadThatSkipsTheCacheRefusesAProviderThatFillsItsRecords()
        => ShouldBeRefused(gateways => new FillingProvider(gateways), physicalKey: true, Row(("RowId", 7)), "SERVICES-61036", readOnly: true);

    // One container, with no Physical key declared, and one record without children: the read answers the record, and a change is refused.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task WithNoPhysicalKeyTheReadThatSkipsTheCacheAnswersTheRecordAndAChangeIsRefused()
    {
        var (provider, gateway, _) = Dual(physicalKey: false);

        var read = await provider.GetUncached(Member, TestContext.Current.CancellationToken);
        var changed = await provider.Change(Member, _ => GenericResult.Success(), TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeOfType<TestDualConfig>().Description.ShouldBe("as stored");
        read.Value.Id.ShouldBe(Member);
        changed.IsFailure.ShouldBeTrue();
        changed.Messages.Select(message => message.Code).ShouldContain("SERVICES-31008");
        gateway.Verify(
            g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // The read copies each row, and that copy once lost every init-only value. A change saves the record it read, so it would have written
    // the loss to the store (r518).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeOfAnotherFieldWritesAnInitOnlyFieldAsItIsStored()
    {
        var (provider, _, writes) = Dual(physicalKey: true);

        var changed = await provider.Change(
            Member,
            record =>
            {
                ((TestDualConfig)record).Note = "changed";
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);

        changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
        writes.Count.ShouldBe(2);
        writes[0].ShouldBeAssignableTo<IConfigurationRetireCommand>();
        var written = writes[1].ShouldBeAssignableTo<IDataCommandWithInput>()!.InputData.ShouldBeOfType<TestDualConfig>();
        written.Note.ShouldBe("changed");
        written.Description.ShouldBe("as stored");
    }

    // A read as of an instant makes the same copy.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadAsOfAnInstantKeepsAnInitOnlyField()
    {
        var (provider, _, _) = Dual(physicalKey: true);

        var read = await provider.Get(Member, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeOfType<TestDualConfig>().Description.ShouldBe("as stored");
    }

    // A copy that cannot be made fails the read: the record is never answered in part, and a change writes nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARecordThatCannotBeCopiedIsAStatedFailureAndIsNeverWritten(bool copyFails)
    {
        var (provider, gateway, writes) = Dual(physicalKey: true, "TestUncopiedConfig");
        gateway.Setup(g => g.Execute<IEnumerable<TestUncopiedConfig>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<TestUncopiedConfig>>.Success([new TestUncopiedConfig { CopyFails = copyFails }]));
        var asked = false;

        var read = await provider.GetUncached(Member, TestContext.Current.CancellationToken);
        var changed = await provider.Change(
            Member,
            _ =>
            {
                asked = true;
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);

        foreach (var result in new[] { read, changed })
        {
            result.IsFailure.ShouldBeTrue();
            if (copyFails)
                result.Code.ShouldNotBeNull().Name.ShouldBe("MappingFailed");
            else
                result.Messages.Select(message => message.Code).ShouldContain("SERVICES-91066");
        }

        asked.ShouldBeFalse();
        writes.ShouldBeEmpty();
    }

    // A change claims the member before it writes any of its rows (FDW-9487): an update-locked read of the current domain row by Id. The
    // claimed row is the version the change read, so it writes; another version answers 42025 and nothing is written; no current row
    // answers 42025 when a plain read now finds one (a replacement) and DomainRowNotFound when it finds none (the member is gone).
    [Theory]
    [InlineData("TheVersionRead", null)]
    [InlineData("AnotherVersion", "SERVICES-42025")]
    [InlineData("NoneAndAReplacement", "SERVICES-42025")]
    [InlineData("NoneAndNoRow", "SERVICES-31062")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AChangeClaimsTheMemberBeforeItWritesAndWritesOnlyTheVersionItRead(string claim, string? refusal)
    {
        var (provider, gateway, writes) = Dual(physicalKey: true);
        var claims = new List<IQueryCommand>();
        var writesBeforeClaim = -1;
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                if (command is IQueryCommand { ClaimsRows: true } claimRead)
                {
                    if (claims.Count == 0)
                        writesBeforeClaim = writes.Count;
                    claims.Add(claimRead);
                    return GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(ClaimedRows(claim));
                }

                IEnumerable<Dictionary<string, object?>> plain = claims.Count > 0 && string.Equals(claim, "NoneAndNoRow", StringComparison.Ordinal)
                    ? []
                    : [Row(("RowId", 7))];
                return GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(plain);
            });

        var changed = await provider.Change(
            Member,
            record =>
            {
                ((TestDualConfig)record).Note = "changed";
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);

        // The change claims first; the save it then makes claims the same row again in the same unit, which holds it already.
        claims.ShouldNotBeEmpty();
        writesBeforeClaim.ShouldBe(0);
        if (refusal is null)
        {
            changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
            writes.Count.ShouldBe(2);
        }
        else
        {
            changed.IsFailure.ShouldBeTrue();
            changed.Messages.Select(message => message.Code).ShouldContain(refusal);
            writes.ShouldBeEmpty();
        }
    }

    // A write by name reads and claims the member in the unit, and is given the id and name the store holds (FDW-10293).
    [Theory]
    [InlineData("TheVersionRead", null)]
    [InlineData("AnotherVersion", "SERVICES-42025")]
    [InlineData("NoneAndNoRow", "SERVICES-31062")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AWriteByNameIsMadeOnlyWhileTheStoreHoldsTheMember(string claim, string? refusal)
    {
        var (provider, gateway, _) = Dual(physicalKey: true);
        var claimed = false;
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                if (command is IQueryCommand { ClaimsRows: true })
                {
                    claimed = true;
                    return GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(ClaimedRows(claim));
                }

                IEnumerable<Dictionary<string, object?>> plain = claimed && string.Equals(claim, "NoneAndNoRow", StringComparison.Ordinal) ? [] : [Row(("RowId", 7))];
                return GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(plain);
            });
        (Guid Id, string Name, bool Claimed)? written = null;

        var held = await provider.WriteHolding(
            "Root",
            (id, name, _) =>
            {
                written = (id, name, claimed);
                return Task.FromResult(GenericResult.Success());
            },
            TestContext.Current.CancellationToken);

        if (refusal is null)
        {
            held.IsSuccess.ShouldBeTrue(held.CurrentMessage);
            held.Value.ShouldBe(Member);
            written.ShouldBe((Member, "Root", true));
        }
        else
        {
            held.IsFailure.ShouldBeTrue();
            held.Messages.Select(message => message.Code).ShouldContain(refusal);
            written.ShouldBeNull();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteByANameNoMemberHasIsNotMade()
    {
        var (provider, gateway, _) = Dual(physicalKey: true);
        gateway.Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<DomainConfiguration>>.Success([]));
        var asked = false;

        var held = await provider.WriteHolding(
            "Gone",
            (_, _, _) =>
            {
                asked = true;
                return Task.FromResult(GenericResult.Success());
            },
            TestContext.Current.CancellationToken);

        held.IsSuccess.ShouldBeTrue(held.CurrentMessage);
        held.Value.ShouldBeNull();
        asked.ShouldBeFalse();
    }

    // What the claim reads: the version the change read (RowId 7), another version (RowId 9), or no current row.
    private static IEnumerable<Dictionary<string, object?>> ClaimedRows(string claim)
    {
        if (string.Equals(claim, "TheVersionRead", StringComparison.Ordinal))
            return [Row(("RowId", 7))];

        return string.Equals(claim, "AnotherVersion", StringComparison.Ordinal) ? [Row(("RowId", 9))] : [];
    }

    // A domain whose one record has no children, and the writes its gateway is sent. The record has an init-only field, or cannot be copied.
    private static (DualProvider Provider, Mock<IConfigurationGateway> Gateway, List<IDataCommand> Writes) Dual(
        bool physicalKey, string container = "TestDualConfig")
    {
        var writes = new List<IDataCommand>();
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([Store(physicalKey, container)]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataGatewayTransaction>.Success(new RecordingTransaction(gateway.Object)));
        gateway.Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<DomainConfiguration>>.Success(
                [new DomainConfiguration { Id = Member, Name = "Root", Domain = "TestDual", Implementation = "Default" }]));
        gateway.Setup(g => g.Execute<IEnumerable<TestDualConfig>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<TestDualConfig>>.Success([new TestDualConfig { Description = "as stored" }]));
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success([Row(("RowId", 7))]));
        gateway.Setup(g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => writes.Add(command))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<ConfigurationWriteResult>.Success(
                command is IConfigurationRetireCommand
                    ? new ConfigurationWriteResult([Row(("RowId", 7))], null)
                    : new ConfigurationWriteResult([], Row(("RowId", 8)))));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var provider = new DualProvider(gateways.Object);
        if (string.Equals(container, "TestUncopiedConfig", StringComparison.Ordinal))
            provider.Register("Default", new UncopiedImplementationProvider(gateways.Object));
        else
            provider.Register("Default", new DualImplementationProvider(gateways.Object));
        return (provider, gateway, writes);
    }

    private static async Task ShouldBeRefused(
        Func<IConfigurationGatewayProvider, ChangingProvider> create, bool physicalKey, Dictionary<string, object?> row, string code,
        bool readOnly = false)
    {
        var gateway = new Mock<IConfigurationGateway>();
        var unit = new RecordingTransaction(gateway.Object);
        gateway.SetupGet(g => g.DataStores).Returns([Store(physicalKey)]);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(unit));
        gateway.Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<DomainConfiguration>>.Success(
                [new DomainConfiguration { Id = Member, Name = "Root", Domain = "TestRoot", Implementation = "Default" }]));
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<Dictionary<string, object?>>>.Success([row]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var provider = create(gateways.Object);
        provider.Register("Default", new TestRootImplementationProvider(gateways.Object));
        var asked = false;

        var result = readOnly
            ? await provider.GetUncached(Member, TestContext.Current.CancellationToken)
            : await provider.Change(
                Member,
                _ =>
                {
                    asked = true;
                    return GenericResult.Success();
                },
                TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.Select(message => message.Code).ShouldContain(code);
        asked.ShouldBeFalse();
        unit.RolledBack.ShouldBeTrue();
        unit.Committed.ShouldBeFalse();
        gateway.Verify(
            g => g.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    internal static Dictionary<string, object?> Row(params (string Column, object? Value)[] values)
        => values.ToDictionary(value => value.Column, value => value.Value, StringComparer.Ordinal);

    internal static IDataStore Store(bool physicalKey, string implementationContainer = "TestRoot")
    {
        var referenced = Key("Physical", "RowId");
        var owner = Key("Foreign", "TestRootDomainRowId", referenced.KeyFields[0].LocalField);
        // A container knows its path, as in a real store: a read names the path from the container it reads.
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Name).Returns("pipe");
        var implementation = Container(implementationContainer, physicalKey ? [Key("Physical", "RowId"), owner] : [owner], [], path.Object);
        var domain = Container("TestRootDomain", [referenced, Key("Logical", "Id")], [new ReferencingKeyBinding(owner, implementation)], path.Object);
        IDataContainer[] containers = [domain, implementation];

        path.Setup(p => p.Containers).Returns(containers);
        path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) =>
            Array.Find(containers, container => string.Equals(container.Name, name, StringComparison.Ordinal)) is { } found
                ? GenericResult<IDataContainer>.Success(found)
                : GenericResult<IDataContainer>.Failure(new GenericMessage($"No container '{name}'")));
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns("PlatformConfiguration");
        store.Setup(s => s.Paths).Returns([path.Object]);
        store.Setup(s => s.Path(It.IsAny<string>())).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        return store.Object;
    }

    private static IDataContainer Container(
        string name, IReadOnlyList<IContainerKey> keys, IReadOnlyList<ReferencingKeyBinding> referencing, IDataNodePath parent)
    {
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Parent).Returns(parent);
        container.Setup(c => c.Keys).Returns(keys);
        container.Setup(c => c.ReferencingKeys).Returns(GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(referencing));
        return container.Object;
    }

    private static IContainerKey Key(string type, string column, IDataField? referenced = null)
    {
        var local = new Mock<IDataField>();
        local.Setup(f => f.Name).Returns(column);
        var keyField = new Mock<IContainerKeyField>();
        keyField.Setup(k => k.LocalField).Returns(local.Object);
        keyField.Setup(k => k.ReferencedField).Returns(referenced);
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyType).Returns((KeyTypeBase)KeyTypes.ByName(type));
        key.Setup(k => k.KeyName).Returns($"{type}_{column}");
        key.Setup(k => k.KeyFields).Returns([keyField.Object]);
        return key.Object;
    }

    /// <summary>A domain provider that offers the change a domain chooses to offer.</summary>
    private class ChangingProvider(IConfigurationGatewayProvider gateways)
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>(
            NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
            gateways,
            "PlatformConfiguration",
            "pipe",
            "TestRootDomain")
    {
        public Task<IGenericResult<ITestRootImplementationConfiguration>> Change(
            Guid id, Func<ITestRootImplementationConfiguration, IGenericResult> change, CancellationToken cancellationToken)
            => ChangeStored(id, change, cancellationToken);

        public Task<IGenericResult<ITestRootImplementationConfiguration>> GetUncached(Guid id, CancellationToken cancellationToken)
            => GetStored(id, cancellationToken);
    }

    /// <summary>A domain provider whose records have no children.</summary>
    internal sealed class DualProvider(IConfigurationGatewayProvider gateways)
        : DomainConfigurationProviderBase<ITestDualConfigImplementationConfiguration>(
            NullLogger<DomainConfigurationProviderBase<ITestDualConfigImplementationConfiguration>>.Instance,
            gateways,
            "PlatformConfiguration",
            "pipe",
            "TestRootDomain")
    {
        public Task<IGenericResult<ITestDualConfigImplementationConfiguration>> Change(
            Guid id, Func<ITestDualConfigImplementationConfiguration, IGenericResult> change, CancellationToken cancellationToken)
            => ChangeStored(id, change, cancellationToken);

        public Task<IGenericResult<ITestDualConfigImplementationConfiguration>> GetUncached(Guid id, CancellationToken cancellationToken)
            => GetStored(id, cancellationToken);

        public Task<IGenericResult<IReadOnlyList<ITestDualConfigImplementationConfiguration>>> GetDeleted(CancellationToken cancellationToken)
            => GetStoredDeleted(cancellationToken);

        public Task<IGenericResult<ITestDualConfigImplementationConfiguration>> Restore(Guid id, CancellationToken cancellationToken)
            => RestoreStored(id, cancellationToken);

        public Task<IGenericResult<Guid?>> PlatformOwnedId(string name, CancellationToken cancellationToken)
            => PlatformOwnedMemberId(name, cancellationToken);
    }

    /// <summary>The implementation provider of those records.</summary>
    internal sealed class DualImplementationProvider(IConfigurationGatewayProvider gateways)
        : ImplementationProviderBase<TestDualConfig, ITestDualConfigImplementationConfiguration>(
            NullLogger<ImplementationProviderBase<TestDualConfig, ITestDualConfigImplementationConfiguration>>.Instance,
            gateways,
            "PlatformConfiguration",
            "pipe",
            "TestDualConfig");

    /// <summary>The implementation provider of records that cannot be copied.</summary>
    private sealed class UncopiedImplementationProvider(IConfigurationGatewayProvider gateways)
        : ImplementationProviderBase<TestUncopiedConfig, ITestDualConfigImplementationConfiguration>(
            NullLogger<ImplementationProviderBase<TestUncopiedConfig, ITestDualConfigImplementationConfiguration>>.Instance,
            gateways,
            "PlatformConfiguration",
            "pipe",
            "TestUncopiedConfig");

    /// <summary>One whose records are filled from another store.</summary>
    private sealed class FillingProvider(IConfigurationGatewayProvider gateways)
        : ChangingProvider(gateways), IConfigurationReadObserver<ITestRootImplementationConfiguration>
    {
        public Task<IGenericResult> Read(
            IReadOnlyList<ITestRootImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult.Success());
    }
}
