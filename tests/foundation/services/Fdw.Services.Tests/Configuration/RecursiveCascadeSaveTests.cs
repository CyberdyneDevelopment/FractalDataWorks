using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// Verifies the N-level recursive child cascade a save performs: an implementation record whose
/// child collection's items carry their own child collections persists every level, with the
/// logical foreign key each level hangs from.
/// </summary>
/// <remarks>
/// Why: the cascade is what makes an aggregate one thing to write. Without it a pipeline's
/// operations and their field mappings are dropped silently on save, which is how they were lost
/// before. The foreign key at each level is its IMMEDIATE owner's -- Strip(owner type) + "Id" --
/// never the root's, matching the DDL (pipe.PipelineOperation.EtlPipelineId,
/// conn.MsSqlConnectionLimit.MsSqlConnectionConfigurationId).
/// </remarks>
[Collection(nameof(ServicesTestCollection))]
public sealed class RecursiveCascadeSaveTests
{

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task GetFailsLoudWhenTheRowNamesAnImplementationNothingIsRegisteredFor()
    {
        var gateway = new HeaderReturningGateway(new DomainConfiguration
        {
            Id = Guid.NewGuid(),
            Name = "Root",
            Domain = "TestRoot",
            Implementation = "Default",
        });
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));

        // Registered under a DIFFERENT name: the row names "Default", which nothing answers for.
        domain.Register("SomeOtherKind", ImplementationProvider(gateway));

        var result = await domain.Get("Root", TestContext.Current.CancellationToken);

        // Fail loud rather than hand back a domain row with no implementation behind it.
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task GetByNameRefusesANameTwoVisibleRowsCarry()
    {
        var first = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var second = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new HeaderReturningGateway(first, second);
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Get("Root", TestContext.Current.CancellationToken);

        // Two tenants' rows can carry one name; answering with the first back would act on one the caller did not
        // choose (FDW-1101). The refusal names both ids so the caller can address one.
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain(first.Id.ToString("D"));
        result.CurrentMessage.ShouldContain(second.Id.ToString("D"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task DeleteByNameRefusesANameTwoVisibleRowsCarry()
    {
        var gateway = new HeaderReturningGateway(
            new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" },
            new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" });
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete("Root", TestContext.Current.CancellationToken);

        // Deleting whichever row came back first would retire another tenant's configuration.
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task DeleteByNameFailsAsMissingForANameNoRowCarries()
    {
        var gateway = new HeaderReturningGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete("Ghost", TestContext.Current.CancellationToken);

        // A row that is not there is not deleted: success here answered 204 for a DELETE of something that never existed.
        result.IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateFailsAsMissingForANameNoRowCarriesAndMintsNothing()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Update(
            new TestRootConfiguration { Id = Guid.Empty }, "TestRoot", "Default", "Ghost", TestContext.Current.CancellationToken);

        // A read that outlived its row (FDW-3179): writing it back must not bring the member back.
        result.IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(result).ShouldBeTrue();
        gateway.SavedConfigs.ShouldBeEmpty();
        gateway.Transaction.RolledBack.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateFailsAsMissingForARecordWhoseIdNamesNoMemberWhereSaveMintsOne()
    {
        var staleRecord = () => new TestRootConfiguration { Id = Guid.NewGuid() };

        var savedGateway = new RecordingGateway();
        var savingDomain = new TestRootDomainProvider(GatewayProviderFor(savedGateway));
        savingDomain.Register("Default", ImplementationProvider(savedGateway));
        var saved = await savingDomain.Save(staleRecord(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        var updatedGateway = new RecordingGateway();
        var updatingDomain = new TestRootDomainProvider(GatewayProviderFor(updatedGateway));
        updatingDomain.Register("Default", ImplementationProvider(updatedGateway));
        var updated = await updatingDomain.Update(staleRecord(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // Save is an upsert by name, so it mints the member; that is right for a create and was the defect for a credential write.
        saved.IsSuccess.ShouldBeTrue();
        savedGateway.SavedConfigs.OfType<DomainConfiguration>().ShouldHaveSingleItem();
        updated.IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(updated).ShouldBeTrue();
        updatedGateway.SavedConfigs.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateRefusesAStaleIdWhenAMemberMadeSinceNowCarriesTheName()
    {
        var reseeded = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new HeaderReturningGateway(reseeded) { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Update(
            new TestRootConfiguration { Id = Guid.NewGuid() }, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // The record was read before a reset; the seed has since made a different member under the same name. Writing the old
        // record into that row would put one person's cached credential state over another's.
        result.IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(result).ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateFailsAsMissingWhenTheRowIsNotThereAndTheIdNamesNoMember()
    {
        var gateway = new HeaderReturningGateway { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Update(
            new TestRootConfiguration { Id = Guid.NewGuid() }, "TestRoot", "Default", "Ghost", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateActsOnTheMemberTheRecordsIdNamesWhenTheNameMatchesSeveralTenantsRows()
    {
        var first = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var second = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new HeaderReturningGateway(first, second) { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Update(
            new TestRootConfiguration { Id = second.Id }, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // FDW-4459: a system scope sees every tenant's rows, so the name matches both; the record's Id says which member is meant.
        // The ambiguity refusal names the ids of the rows it could not choose between; the write must not end that way.
        (result.CurrentMessage ?? string.Empty).ShouldNotContain(first.Id.ToString("D"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateStillRefusesANameSeveralRowsCarryWhenTheRecordsIdIsNoneOfThem()
    {
        var first = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var second = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new HeaderReturningGateway(first, second) { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Update(
            new TestRootConfiguration { Id = Guid.NewGuid() }, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(first.Id.ToString("D"));
        result.CurrentMessage.ShouldContain(second.Id.ToString("D"));
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task CreateMintsAMemberForANameNoRowCarries()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Create(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        gateway.SavedConfigs.OfType<DomainConfiguration>().ShouldHaveSingleItem();
        gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task CreateRefusesANameAMemberAlreadyCarries()
    {
        var existing = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };

        var createdGateway = new HeaderReturningGateway(existing) { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var creatingDomain = new TestRootDomainProvider(GatewayProviderFor(createdGateway));
        creatingDomain.Register("Default", ImplementationProvider(createdGateway));
        var created = await creatingDomain.Create(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // Save is an upsert by name; a create that used it wrote over the member carrying the name (FDW-3208).
        created.IsSuccess.ShouldBeFalse();
        created.Messages[^1].Code.ShouldBe("SERVICES-40001");
        createdGateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task CreateRefusesARecordWhoseIdNamesAMemberUnderAnotherName()
    {
        var existing = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new HeaderReturningGateway(existing) { FiltersByKey = true, DataStores = [RecordingGateway.TestRootStore()] };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Create(
            new TestRootConfiguration { Id = existing.Id }, "TestRoot", "Default", "Renamed", TestContext.Current.CancellationToken);

        // Written under a free name, a record carrying that Id would rename the member: an update, not a create.
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("SERVICES-40001");
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task DomainSaveStampsTheDomainIdOntoTheImplementation()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // The implementation row hangs from the domain row by the Foreign key its container declares,
        // filled from the key values the domain row's write returned. Left empty, the database refused
        // the implementation row with a NULL TestRootDomainRowId.
        result.IsSuccess.ShouldBeTrue();
        var domainRow = gateway.SavedConfigs.OfType<DomainConfiguration>().ShouldHaveSingleItem();
        var implementation = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        implementation.Id.ShouldBe(domainRow.Id);
        gateway.SavedFields[implementation]["TestRootDomainRowId"].ShouldBe(gateway.RowIdOf(domainRow));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task DomainSaveAbandonsTheDomainRowItMintedWhenTheImplementationIsRefused()
    {
        var gateway = new RecordingGateway { RefuseImplementation = true };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // Both rows are written in one unit, so the refused implementation takes the domain row with
        // it. The row is abandoned rather than deleted afterwards: the removal this replaces was
        // itself a write that could fail, and when it did the row stayed, naming an implementation
        // that does not exist.
        result.IsSuccess.ShouldBeFalse();
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
        gateway.Deleted.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMoveToAnotherImplementationThatFailsAfterTheOldRowsAreRetiredRollsTheWholeUnitBack()
    {
        // FDW-6806: a record naming another implementation than the stored one moves the member. The old implementation's rows are retired, the
        // domain row is given the new implementation in place, and then the new implementation's row is refused.
        var stored = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, RefuseImplementation = true };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Moved", "Root", TestContext.Current.CancellationToken);

        // The retire and the move of the domain row ran inside the unit before the refusal, and the unit was abandoned, so the stored member, its
        // domain row naming "Default" and the old implementation's rows, is what the store still holds.
        result.IsSuccess.ShouldBeFalse();
        gateway.Retires.ShouldHaveSingleItem("the old implementation's rows; the domain row is not retired");
        gateway.Issued.ShouldContain(name => name.StartsWith("UpdateCommand", StringComparison.Ordinal));
        gateway.SavedConfigs.OfType<DomainConfiguration>().ShouldBeEmpty();
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMoveToAnotherImplementationKeepsTheIdAndCommitsOnce()
    {
        var stored = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Moved", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        gateway.Retires.ShouldHaveSingleItem();
        gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem().Id.ShouldBe(stored.Id, "the member keeps its Id across the move");
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Default", "Moved")]
    [InlineData("Moved", "Default")]
    public async Task AMoveThatChangesNoListFieldWritesNoSecondDomainRowUnderTheId(string from, string to)
    {
        // A domain table whose unique index on Id has no version filter refuses a second row under the Id, so the move changes the row in place.
        var stored = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = from };
        var gateway = new RecordingGateway { StoredRow = stored };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", to, "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        gateway.SavedConfigs.OfType<DomainConfiguration>().ShouldBeEmpty();
        gateway.Retires.ShouldHaveSingleItem().KeyValues.ShouldNotContain(stored.Id, "the domain row is not retired");
        gateway.Issued.Count(name => name.StartsWith("UpdateCommand", StringComparison.Ordinal)).ShouldBe(1);
        gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem().Id.ShouldBe(stored.Id);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMoveThatAlsoRenamesWritesTheNewNameWithTheImplementationInPlace()
    {
        var stored = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, FiltersByKey = true };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Moved", "Renamed", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        gateway.SavedConfigs.OfType<DomainConfiguration>().ShouldBeEmpty();
        var move = gateway.Updates.OfType<UpdateCommand<DomainRowMove>>().ShouldHaveSingleItem();
        move.SeeksRows.ShouldBeTrue("a scan locks other members' rows, and two moves deadlock (FDW-10448)");
        var moved = move.Data;
        moved.Implementation.ShouldBe("Moved");
        moved.Name.ShouldBe("Renamed", "a move does not drop the rename the same save asks for");
        gateway.Updates.OfType<UpdateCommand<DomainRowRename>>().ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APlacedProviderPlacesAMintedMemberInTheUnitThatMadeIt()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement();
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // FDW-3692: made and placed together, so a member is never made unplaced.
        result.IsSuccess.ShouldBeTrue();
        var made = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        var request = placement.Placed.ShouldHaveSingleItem();
        request.Kind.ShouldBe("TestKind");
        request.Name.ShouldBe("Root");
        request.Id.ShouldBe(made.Id);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APreparerIsAskedBeforeTheUnitOpensAndIsGivenTheRecordTheObserverGets()
    {
        var events = new List<string>();
        var gateway = new RecordingGateway { Events = events };
        var domain = new TestPreparedRootDomainProvider(GatewayProviderFor(gateway), events, fails: false);
        domain.Register("Default", ImplementationProvider(gateway));
        var record = new TestRootConfiguration();

        var result = await domain.Save(record, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // FDW-7256: what the write needs from another store is read before the unit holds a lock, never inside it.
        result.IsSuccess.ShouldBeTrue();
        events.ShouldBe(["prepare", "begin", "written"]);
        domain.Prepared.ShouldHaveSingleItem().ShouldBeSameAs(record);
        domain.Observed.ShouldHaveSingleItem().ShouldBeSameAs(record);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailedPreparationFailsTheSaveBeforeAnyUnitIsOpened()
    {
        var events = new List<string>();
        var gateway = new RecordingGateway { Events = events };
        var domain = new TestPreparedRootDomainProvider(GatewayProviderFor(gateway), events, fails: true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("preparation refused");
        events.ShouldBe(["prepare"]);
        gateway.SavedConfigs.ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeFalse();
        gateway.Transaction.RolledBack.ShouldBeFalse();
    }

    // FDW-8232: a provider's gate decides whether the caller may write before anything else happens, on every write and removal.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGateThatRefusesTheWriteFailsTheSaveBeforeItIsPreparedOrAnyUnitIsOpened()
    {
        var events = new List<string>();
        var gateway = new RecordingGateway { Events = events };
        var domain = new TestGatedRootDomainProvider(GatewayProviderFor(gateway), events, admits: false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("gate refused");
        events.ShouldBe(["gate"]);
        gateway.SavedConfigs.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGateThatRefusesTheWriteFailsASaveIntoTheCallersUnitAndWritesNothing()
    {
        var events = new List<string>();
        var gateway = new RecordingGateway { Events = events };
        var domain = new TestGatedRootDomainProvider(GatewayProviderFor(gateway), events, admits: false);
        domain.Register("Default", ImplementationProvider(gateway));
        var unit = await domain.OpenUnit(TestContext.Current.CancellationToken);
        await using var scope = unit.Value!;

        var result = await domain.Save(new TestRootConfiguration(), "TestRoot", "Default", "Root", scope, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("gate refused");
        events.ShouldNotContain("prepare");
        gateway.SavedConfigs.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGateThatRefusesTheRemovalFailsTheDeleteAndRemovesNothing()
    {
        var stored = StoredMember();
        var events = new List<string>();
        var gateway = StoredAggregate(stored);
        var domain = new TestGatedRootDomainProvider(GatewayProviderFor(gateway), events, admits: false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete(stored.Id, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("gate refused");
        // FDW-9293: the gate is asked of the name the id's stored row has, never of the id's text.
        events.ShouldContain($"gate-removal:{stored.Name}");
        gateway.Deleted.ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnIdThatIsNoRowIsRefusedAsMissingAndNoGateJudgesItAsAName()
    {
        var events = new List<string>();
        var gateway = new HeaderReturningGateway();
        var domain = new TestGatedRootDomainProvider(GatewayProviderFor(gateway), events, admits: true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete(Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
        events.ShouldNotContain(e => e.StartsWith("gate-removal", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGateThatAdmitsTheWriteLetsTheSaveGoOnAsBefore()
    {
        var events = new List<string>();
        var gateway = new RecordingGateway { Events = events };
        var domain = new TestGatedRootDomainProvider(GatewayProviderFor(gateway), events, admits: true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        events[0].ShouldBe("gate");
        events.ShouldContain("begin");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailingPlacementFailsTheWriteAndRollsTheUnitBack()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement { Fails = true };
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // A member whose placement could not be made is not made: the unit holding its rows is abandoned with it.
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("placement refused");
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeletedMemberIsUnplacedInTheUnitThatDeletesIt()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var placement = new RecordingPlacement();
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete(stored.Id, TestContext.Current.CancellationToken);

        // FDW-8470: the member is unplaced whether or not it needs placing now, and the delete commits with it.
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var unplaced = placement.Unplaced.ShouldHaveSingleItem();
        unplaced.Kind.ShouldBe("TestKind");
        unplaced.Id.ShouldBe(stored.Id);
        unplaced.Name.ShouldBe(stored.Name);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailingUnplacementFailsTheDeleteAndRollsTheUnitBack()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), new RecordingPlacement { UnplaceFails = true }, _ => false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Delete(stored.Id, TestContext.Current.CancellationToken);

        // The member's rows are retired in the unit before it is unplaced (scn5, FDW-9475), so the unit going back is what keeps them.
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("unplacement refused");
        gateway.Deleted.ShouldContain(stored.Id);
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AProviderThatDoesNotDeclarePlacementUnplacesNothing()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var domain = Observing(gateway);

        var result = await domain.Delete(stored.Id, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberThatNeedsNoPlacementIsNotPlaced()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement();
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // A member that already has an owner of its own (a variation a workspace owns) is made as before.
        result.IsSuccess.ShouldBeTrue();
        placement.Placed.ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatedPlacePlacesTheMemberThereAndTheDefaultPlacementDoesNotRun()
    {
        List<string> events = [];
        var gateway = new RecordingGateway { Events = events };
        var placement = new RecordingPlacement { Events = events };
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        IGenericResult result;
        using (StatedPlacement.State("Team", "TestKind"))
        {
            result = await domain.Save(
                new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        }

        // FDW-9475: the workspace a create states owns the member, in the unit that made it, and the default placement is not written.
        result.IsSuccess.ShouldBeTrue();
        var made = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        placement.Resolved.ShouldHaveSingleItem().Place.ShouldBe("Team");
        var (request, workspaceId) = placement.PlacedIn.ShouldHaveSingleItem();
        workspaceId.ShouldBe(RecordingPlacement.StatedWorkspaceId);
        request.Id.ShouldBe(made.Id);
        request.Kind.ShouldBe("TestKind");
        placement.Placed.ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeTrue();

        // The place is read before the unit opens (scn4): a read on another connection while the unit holds locks can deadlock where the server cannot see it.
        events.ShouldBe(["resolve", "begin"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatedPlaceThatIsRefusedFailsTheWriteBeforeTheUnitOpensAndNeverFallsBackToTheDefault()
    {
        List<string> events = [];
        var gateway = new RecordingGateway { Events = events };
        var placement = new RecordingPlacement { ResolveFails = true, Events = events };
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        IGenericResult result;
        using (StatedPlacement.State("Team", "TestKind"))
        {
            result = await domain.Save(
                new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        }

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("stated place refused");
        placement.Placed.ShouldBeEmpty();
        placement.PlacedIn.ShouldBeEmpty();
        events.ShouldBe(["resolve"]);
        gateway.SavedConfigs.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatedPlaceThatFailsToBeWrittenRollsTheWriteBack()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement { PlaceInFails = true };
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        IGenericResult result;
        using (StatedPlacement.State("Team", "TestKind"))
        {
            result = await domain.Save(
                new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        }

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("placing in the stated place failed");
        placement.Placed.ShouldBeEmpty();
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatementForAnotherKindLeavesTheMemberPlacedAsBefore()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement();
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => true);
        domain.Register("Default", ImplementationProvider(gateway));

        IGenericResult result;
        using (StatedPlacement.State("Team", "OtherKind"))
        {
            result = await domain.Save(
                new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        }

        // A save that makes a member of another kind on the way (a data set a pipeline save writes) places it as it would with no statement.
        result.IsSuccess.ShouldBeTrue();
        placement.Placed.ShouldHaveSingleItem();
        placement.Resolved.ShouldBeEmpty();
        placement.PlacedIn.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberWithAnOwnerOfItsOwnAndAStatedPlaceIsRefused()
    {
        var gateway = new RecordingGateway();
        var placement = new RecordingPlacement();
        var domain = new TestPlacedRootDomainProvider(GatewayProviderFor(gateway), placement, _ => false);
        domain.Register("Default", ImplementationProvider(gateway));

        IGenericResult result;
        using (StatedPlacement.State("Team", "TestKind"))
        {
            result = await domain.Save(
                new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        }

        // Two owners stated for one thing: neither is chosen for the caller, and the stated place is not even read.
        result.IsSuccess.ShouldBeFalse();
        placement.Resolved.ShouldBeEmpty();
        placement.PlacedIn.ShouldBeEmpty();
        placement.Placed.ShouldBeEmpty();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnObservingProviderWritesMoreInTheUnitOfEveryWriteOfAMember()
    {
        var gateway = new RecordingGateway();
        var domain = new TestObservedRootDomainProvider(GatewayProviderFor(gateway), fails: false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // FDW-6121: told of the record as written, with the Id it was saved under, before the unit commits.
        result.IsSuccess.ShouldBeTrue();
        var made = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        var observed = domain.Observed.ShouldHaveSingleItem();
        observed.Id.ShouldBe(made.Id);
        domain.UnitSeenOpen.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailingObserverFailsTheWriteAndRollsTheUnitBack()
    {
        var gateway = new RecordingGateway();
        var domain = new TestObservedRootDomainProvider(GatewayProviderFor(gateway), fails: true);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // A member whose copy could not be written is not written: the unit holding its rows is abandoned with it.
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("observer refused");
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AProviderThatDoesNotDeclareAnObserverWritesNothingMore()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AProviderThatDoesNotDeclarePlacementPlacesNothing()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    // FDW-10801: a provider that declares a rename gate is asked with both names, before a row of the member is written.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARenameIsWrittenOnlyWhenTheRenameGateAdmitsIt(bool admits)
    {
        var stored = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, FiltersByKey = true };
        var domain = new TestRenameGatedRootDomainProvider(GatewayProviderFor(gateway), admits);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Default", "Renamed", TestContext.Current.CancellationToken);

        domain.Asked.ShouldBe([(stored.Id, "Root", "Renamed")]);
        result.IsSuccess.ShouldBe(admits, result.CurrentMessage);
        gateway.Transaction.Committed.ShouldBe(admits);
        gateway.SavedConfigs.OfType<TestRootConfiguration>().Count().ShouldBe(admits ? 1 : 0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveUnderTheStoredNameDoesNotAskTheRenameGate()
    {
        var stored = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, FiltersByKey = true };
        var domain = new TestRenameGatedRootDomainProvider(GatewayProviderFor(gateway), admits: false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        domain.Asked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Root", true, false)]
    [InlineData("Renamed", true, true)]
    [InlineData("New", false, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheNameGateIsAskedOnlyWhenTheWriteGivesTheMemberAName(string name, bool isStored, bool asks)
    {
        var stored = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, FiltersByKey = true };
        var domain = new TestNameGatedRootDomainProvider(GatewayProviderFor(gateway), admits: false);
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = isStored ? stored.Id : Guid.NewGuid() }, "TestRoot", "Default", name, TestContext.Current.CancellationToken);

        domain.Asked.Count.ShouldBe(asks ? 1 : 0);
        result.IsFailure.ShouldBe(asks, result.CurrentMessage);
        gateway.Transaction.Committed.ShouldBe(!asks);
        gateway.SavedConfigs.OfType<TestRootConfiguration>().Count().ShouldBe(asks ? 0 : 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARenameSavesTheImplementationBeforeItUpdatesTheDomainRow()
    {
        var stored = new DomainConfiguration { Id = Guid.NewGuid(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored, FiltersByKey = true };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Default", "Renamed", TestContext.Current.CancellationToken);

        // FDW-9382: a delete and a re-version of the member write its implementation before its domain row; a rename takes the same order, so
        // the three cannot wait on each other in opposite order.
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var update = gateway.Issued.FindIndex(kind => kind.StartsWith("UpdateCommand", StringComparison.Ordinal));
        var implementation = gateway.Issued.FindLastIndex(kind => kind.StartsWith("ConfigurationSaveCommand", StringComparison.Ordinal));
        update.ShouldBeGreaterThan(-1);
        implementation.ShouldBeGreaterThan(-1);
        implementation.ShouldBeLessThan(update);
        gateway.Updates.OfType<UpdateCommand<DomainRowRename>>().ShouldHaveSingleItem().SeeksRows.ShouldBeTrue(
            "a scan locks other members' rows, and two renames deadlock (FDW-10448)");
        var saved = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        saved.Id.ShouldBe(stored.Id);
        gateway.SavesReplacing[saved].ShouldBeTrue("a rename keeps the row's keys, so the implementation's current row is read, closed and written again (FDW-9458)");
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMintWritesTheImplementationWithoutReadingCurrentRows()
    {
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration(), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        // FDW-9458: the domain row is new, so no row of the implementation hangs from its key; reading current rows under it would only ask for locks
        // on other members' rows after the domain row is held.
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var implementation = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        gateway.SavesReplacing[implementation].ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMoveWritesTheNewImplementationWithoutReadingCurrentRows()
    {
        var stored = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };
        var gateway = new RecordingGateway { StoredRow = stored };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id }, "TestRoot", "Moved", "Root", TestContext.Current.CancellationToken);

        // The moved member's domain row is a new version, so the new implementation's row hangs from a key nothing hangs from yet (FDW-9458).
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var implementation = gateway.SavedConfigs.OfType<TestRootConfiguration>().ShouldHaveSingleItem();
        gateway.SavesReplacing[implementation].ShouldBeFalse();
    }

    private static IEnumerable<FilterCondition> Conditions(IFilterNode node)
    {
        if (node is FilterCondition condition)
        {
            yield return condition;
            yield break;
        }

        if (node is FilterGroup group)
        {
            foreach (var child in group.Nodes)
                foreach (var nested in Conditions(child))
                    yield return nested;
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SaveFailsWhenTheImplementationTypeHasNoMapper()
    {
        // FDW-3587: with no mapper the cascade cannot know the type's child collections. It answered
        // success with no children written, while a read of the same type fails. Since FDW-8314 the domain
        // refuses the implementation when it attaches (SERVICES-60007), and a save of it answers that refusal.
        var gateway = new RecordingGateway();
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        var attached = domain.Register("Unmapped", new TestUnmappedRootImplementationProvider(GatewayProviderFor(gateway)));

        var result = await domain.Save(
            new TestUnmappedRootConfiguration(), "TestRoot", "Unmapped", "Root", TestContext.Current.CancellationToken);

        attached.Messages[^1].Code.ShouldBe("SERVICES-60007");
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("SERVICES-60007");
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain(nameof(TestUnmappedRootConfiguration));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SaveOverAPriorVersionFailsWhenTheImplementationTypeHasNoMapper()
    {
        // FDW-3587: retiring the replaced version's children needs the owner's mapper. Without one the
        // retire answered success and left the old children current under a retired row. Since FDW-8314 the
        // domain refuses the implementation when it attaches (SERVICES-60007), so a save over a prior version
        // never reaches the retire: it answers the refusal and writes nothing.
        var gateway = new RecordingGateway { ReplacesUnmappedVersion = true };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        var attached = domain.Register("Unmapped", new TestUnmappedRootImplementationProvider(GatewayProviderFor(gateway)));

        var result = await domain.Save(
            new TestUnmappedRootConfiguration(), "TestRoot", "Unmapped", "Root", TestContext.Current.CancellationToken);

        attached.Messages[^1].Code.ShouldBe("SERVICES-60007");
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("SERVICES-60007");
        gateway.SavedConfigs.ShouldBeEmpty();
    }

    // ========================================================================
    // Children a write removes (FDW-8006)
    // ========================================================================

    private static readonly Guid ObservedOp = Guid.Parse("80060000-0000-0000-0000-000000000001");
    private static readonly Guid KeptMap = Guid.Parse("80060000-0000-0000-0000-000000000002");
    private static readonly Guid GoneMap = Guid.Parse("80060000-0000-0000-0000-000000000003");

    internal static DomainConfiguration StoredMember() =>
        new() { Id = Guid.CreateVersion7(), Name = "Root", Domain = "TestRoot", Implementation = "Default" };

    // A store that holds one member with one operation of two mappings: what each retire answers, by container.
    internal static RecordingGateway StoredAggregate(DomainConfiguration stored) => new()
    {
        StoredRow = stored,
        DataStores = [RecordingGateway.TestRootStoreWithChildren()],
        RetiredRows = new(StringComparer.Ordinal)
        {
            ["TestRoot"] = [new(StringComparer.Ordinal) { ["RowId"] = 1 }],
            ["TestOp"] = [new(StringComparer.Ordinal) { ["RowId"] = 2, ["Id"] = ObservedOp }],
            ["TestMap"] = [new(StringComparer.Ordinal) { ["RowId"] = 3, ["Id"] = KeptMap }, new(StringComparer.Ordinal) { ["RowId"] = 4, ["Id"] = GoneMap }],
        },
    };

    private static TestRootConfiguration RootWith(Guid id, params Guid[] mappings) => new()
    {
        Id = id,
        Operations = [new TestOpConfiguration { Id = ObservedOp, Mappings = [.. mappings.Select(mapping => new TestMapConfiguration { Id = mapping })] }],
    };

    private static TestRemovalObservingRootDomainProvider Observing(IConfigurationGateway gateway, bool fails = false)
    {
        var domain = new TestRemovalObservingRootDomainProvider(GatewayProviderFor(gateway), fails);
        domain.Register("Default", ImplementationProvider(gateway));
        domain.Register("Moved", ImplementationProvider(gateway));
        return domain;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveHandsTheObserverTheChildrenItNoLongerWritesAndNoOthers()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var domain = Observing(gateway);

        var result = await domain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var removal = domain.Removals.ShouldHaveSingleItem();
        removal.ChildType.ShouldBe(typeof(TestMapConfiguration));
        removal.ChildIds.ShouldBe([GoneMap]);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateHandsTheObserverTheChildrenItNoLongerWritesAndNoOthers()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var domain = Observing(gateway);

        var result = await domain.Update(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var removal = domain.Removals.ShouldHaveSingleItem();
        removal.ChildType.ShouldBe(typeof(TestMapConfiguration));
        removal.ChildIds.ShouldBe([GoneMap]);
        gateway.Transaction.Committed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("Moved")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteThatKeepsEveryChildHandsTheObserverNothing(string implementation)
    {
        var stored = StoredMember();
        var domain = Observing(StoredAggregate(stored));

        var result = await domain.Save(RootWith(stored.Id, KeptMap, GoneMap), "TestRoot", implementation, "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        domain.Removals.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveThatRemovesAParentChildHandsTheObserverItsChildren()
    {
        var stored = StoredMember();
        var domain = Observing(StoredAggregate(stored));

        var result = await domain.Save(
            new TestRootConfiguration { Id = stored.Id, Operations = [] }, "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        domain.Removals.ShouldHaveSingleItem().ChildIds.ShouldBe([KeptMap, GoneMap], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMoveToAnotherImplementationThatDropsAChildHandsItOver()
    {
        var stored = StoredMember();
        var domain = Observing(StoredAggregate(stored));

        var result = await domain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Moved", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        domain.Removals.ShouldHaveSingleItem().ChildIds.ShouldBe([GoneMap]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADomainThatDeclaresNothingIssuesTheSameCommandsAsBefore()
    {
        var stored = StoredMember();
        var undeclared = StoredAggregate(stored);
        var plain = new TestRootDomainProvider(GatewayProviderFor(undeclared));
        plain.Register("Default", ImplementationProvider(undeclared));
        var declared = StoredAggregate(stored);
        var observing = Observing(declared);

        var saved = await plain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);
        var observed = await observing.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        observed.IsSuccess.ShouldBeTrue(observed.CurrentMessage);
        // The replaced version's operation and its mappings are retired; the implementation, the operation and the kept mapping are written.
        undeclared.Retires.Count.ShouldBe(2);
        undeclared.SavedConfigs.Count.ShouldBe(3);
        declared.Issued.ShouldBe(undeclared.Issued);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteHandsTheObserverEveryChild()
    {
        var stored = StoredMember();
        var domain = Observing(StoredAggregate(stored));

        var result = await domain.Delete(stored.Id, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        domain.Removals.ShouldHaveSingleItem().ChildIds.ShouldBe([KeptMap, GoneMap], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnObserverThatFailsRollsTheWholeWriteBack()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        var domain = Observing(gateway, fails: true);

        var result = await domain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        gateway.Transaction.RolledBack.ShouldBeTrue();
        gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARetireOfAnObservedChildThatAnswersNoIdFailsTheWrite()
    {
        var stored = StoredMember();
        var gateway = StoredAggregate(stored);
        gateway.RetiredRows["TestMap"] = [new(StringComparer.Ordinal) { ["RowId"] = 3 }];
        var domain = Observing(gateway);

        var result = await domain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("answered no Logical key value");
        domain.Removals.ShouldBeEmpty();
        gateway.Transaction.RolledBack.ShouldBeTrue();
    }

    // A child under its owner's durable Id is written as a new version of itself. The rows under the replaced version's row are closed
    // then, or they stay current and a unique index on their Id refuses the ones written under the new row (FDW-9855).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASaveThatReplacesAChildsVersionClosesTheRowsUnderTheReplacedOne()
    {
        var stored = StoredMember();
        var gateway = new RecordingGateway
        {
            StoredRow = stored,
            DataStores = [RecordingGateway.TestRootStoreWithDurableOperations()],
            ReplacedOperationRowId = 7,
        };
        var domain = new TestRootDomainProvider(GatewayProviderFor(gateway));
        domain.Register("Default", ImplementationProvider(gateway));

        var result = await domain.Save(RootWith(stored.Id, KeptMap), "TestRoot", "Default", "Root", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        // A retire by Foreign key states the rows' fields: the mappings under the replaced operation version (RowId 7).
        gateway.Retires.ShouldContain(retire => retire.FieldValues != null
            && retire.FieldValues.Any(field => string.Equals(field.Key, "TestOpRowId", StringComparison.Ordinal) && Equals(field.Value, 7)));
    }

    internal static TestRootImplementationProvider ImplementationProvider(IConfigurationGateway gateway)
        => new(GatewayProviderFor(gateway));

    // ========================================================================
    // Test infrastructure: a 3-level configuration hierarchy
    // ========================================================================

    /// <summary>The implementation record, owning a child collection.</summary>
    [GenerateMapper]
    public sealed class TestRootConfiguration : ITestRootImplementationConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Implementation { get; set; } = "Default";

        // Read only where a store declares the operations under the implementation's durable Id; a collection under its row has no mode.
        [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
        public IList<TestOpConfiguration> Operations { get; set; } = [];
    }

    /// <summary>Operation holding its own child collection (mappings).</summary>
    [GenerateMapper]
    public sealed class TestOpConfiguration : IGenericConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        /// <summary>FK to the record that owns it, set by the cascade (Strip(TestRootConfiguration)+"Id").</summary>
        public Guid TestRootId { get; set; }

        public IList<TestMapConfiguration> Mappings { get; set; } = [];
    }

    /// <summary>Leaf field mapping.</summary>
    [GenerateMapper]
    public sealed class TestMapConfiguration : IGenericConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        /// <summary>FK to the parent operation, set by the cascade (Strip(TestOpConfiguration)+"Id").</summary>
        public Guid TestOpId { get; set; }
    }

    /// <summary>The provider under test: an implementation provider owns the cascade.</summary>
    public sealed class TestRootImplementationProvider
        : ImplementationProviderBase<TestRootConfiguration, ITestRootImplementationConfiguration>
    {
        public TestRootImplementationProvider(
            IConfigurationGatewayProvider gatewayProvider,
            ILogger<ImplementationProviderBase<TestRootConfiguration, ITestRootImplementationConfiguration>>? logger = null)
            : base(
                logger ?? NullLogger<ImplementationProviderBase<TestRootConfiguration, ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRoot")
        {
        }
    }

    /// <summary>An implementation record with no generated mapper (FDW-3587).</summary>
    public sealed class TestUnmappedRootConfiguration : ITestRootImplementationConfiguration
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Implementation { get; set; } = "Unmapped";
    }

    /// <summary>Writes <see cref="TestUnmappedRootConfiguration"/> into the same container as the mapped root.</summary>
    public sealed class TestUnmappedRootImplementationProvider
        : ImplementationProviderBase<TestUnmappedRootConfiguration, ITestRootImplementationConfiguration>
    {
        public TestUnmappedRootImplementationProvider(IConfigurationGatewayProvider gatewayProvider)
            : base(
                NullLogger<ImplementationProviderBase<TestUnmappedRootConfiguration, ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRoot")
        {
        }
    }

    /// <summary>The domain provider: it owns the registry and dispatches by the row's implementation.</summary>
    public sealed class TestRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>
    {
        public TestRootDomainProvider(
            IConfigurationGatewayProvider gatewayProvider,
            ILogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>? logger = null)
            : base(
                logger ?? NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
        }
    }

    /// <summary>The domain provider declared filling (FDW-6208): it is handed the members of every read, once for the set, to fill from another domain.</summary>
    public sealed class TestFillingRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationReadObserver<ITestRootImplementationConfiguration>
    {
        private readonly bool _fails;

        public TestFillingRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool fails = false)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _fails = fails;
        }

        /// <summary>Gets the sets it was handed: one entry for each call, with the Ids the records held when it was called.</summary>
        public List<List<Guid>> Filled { get; } = [];

        public Task<IGenericResult> Read(IReadOnlyList<ITestRootImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        {
            Filled.Add([.. records.Select(record => record.Id)]);
            return Task.FromResult(_fails ? GenericResult.Failure(new GenericMessage("fill refused")) : GenericResult.Success());
        }
    }

    /// <summary>The domain provider declared filling the children of a child read (FDW-6777): it is handed the member's Id and the children read, once for the read.</summary>
    public sealed class TestChildFillingRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationChildReadObserver<ITestRootImplementationConfiguration>
    {
        private readonly bool _fails;

        public TestChildFillingRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool fails = false)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _fails = fails;
        }

        /// <summary>Gets each call it was handed: the member's Id and the names of the children, in the order read.</summary>
        public List<(Guid MemberId, List<string> Children)> Filled { get; } = [];

        public Task<IGenericResult> ReadChildren<TChild>(Guid memberId, IReadOnlyList<TChild> children, CancellationToken cancellationToken = default)
        {
            Filled.Add((memberId, [.. children.Select(child => child is TestOpConfiguration op ? op.Name : "?")]));
            return Task.FromResult(_fails ? GenericResult.Failure(new GenericMessage("child fill refused")) : GenericResult.Success());
        }
    }

    /// <summary>The domain provider declared placed (FDW-3692): what it makes is handed to the placement it was given.</summary>
    public sealed class TestPlacedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IPlacedConfigurationProvider<ITestRootImplementationConfiguration>
    {
        private readonly Func<ITestRootImplementationConfiguration, bool> _needs;

        public TestPlacedRootDomainProvider(
            IConfigurationGatewayProvider gatewayProvider,
            IConfigurationPlacement placement,
            Func<ITestRootImplementationConfiguration, bool> needs)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            Placement = placement;
            _needs = needs;
        }

        public IConfigurationPlacement Placement { get; }

        public string PlacementKind => "TestKind";

        public bool Needs(ITestRootImplementationConfiguration record) => _needs(record);
    }

    /// <summary>The placed domain provider that also states the link kinds its members are unplaced from (FDW-8740).</summary>
    public sealed class TestLinkedPlacedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IPlacedConfigurationProvider<ITestRootImplementationConfiguration>,
          IWorkspaceLinkedConfigurationProvider<ITestRootImplementationConfiguration>
    {
        private readonly IReadOnlyList<string> _kinds;

        public TestLinkedPlacedRootDomainProvider(
            IConfigurationGatewayProvider gatewayProvider,
            IConfigurationPlacement placement,
            IReadOnlyList<string> kinds)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            Placement = placement;
            _kinds = kinds;
        }

        public IConfigurationPlacement Placement { get; }

        public string PlacementKind => "TestKind";

        public bool Needs(ITestRootImplementationConfiguration record) => true;

        public IReadOnlyList<string> LinkKinds(string implementation) => _kinds;

        public IReadOnlyList<string> LinkKinds() => _kinds;
    }

    /// <summary>The domain provider declared hearing of removed mappings (FDW-8006): it notes what each write hands it.</summary>
    public sealed class TestRemovalObservingRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationChildRemovalObserver<ITestRootImplementationConfiguration>
    {
        private readonly bool _fails;

        public TestRemovalObservingRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool fails)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _fails = fails;
        }

        public IReadOnlyCollection<Type> ObservedChildTypes { get; } = [typeof(TestMapConfiguration)];

        public List<(Type ChildType, IReadOnlyCollection<Guid> ChildIds)> Removals { get; } = [];

        public Task<IGenericResult> Removed(Type childType, IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Removals.Add((childType, childIds));
            return Task.FromResult(_fails ? GenericResult.Failure(new GenericMessage("removal refused")) : GenericResult.Success());
        }
    }

    /// <summary>The domain provider declared observing (FDW-6121): it is told of every member it writes, in the unit that wrote it.</summary>
    public sealed class TestObservedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationWriteObserver<ITestRootImplementationConfiguration>
    {
        private readonly bool _fails;

        public TestObservedRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool fails)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _fails = fails;
        }

        public List<ITestRootImplementationConfiguration> Observed { get; } = [];

        public bool UnitSeenOpen { get; private set; }

        public Task<IGenericResult> Written(ITestRootImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Observed.Add(record);
            UnitSeenOpen = unit is not null;
            return Task.FromResult(_fails ? GenericResult.Failure(new GenericMessage("observer refused")) : GenericResult.Success());
        }
    }

    /// <summary>The domain provider that declares it needs something before its unit opens (FDW-7256): it notes <c>prepare</c> and <c>written</c> so a test can order them against the unit.</summary>
    public sealed class TestPreparedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationWritePreparer<ITestRootImplementationConfiguration>,
          IConfigurationWriteObserver<ITestRootImplementationConfiguration>
    {
        private readonly List<string> _events;
        private readonly bool _fails;

        public TestPreparedRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, List<string> events, bool fails)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _events = events;
            _fails = fails;
        }

        public List<ITestRootImplementationConfiguration> Prepared { get; } = [];

        public List<ITestRootImplementationConfiguration> Observed { get; } = [];

        public Task<IGenericResult> Prepare(ITestRootImplementationConfiguration record, CancellationToken cancellationToken = default)
        {
            _events.Add("prepare");
            Prepared.Add(record);
            return Task.FromResult(_fails ? GenericResult.Failure(new GenericMessage("preparation refused")) : GenericResult.Success());
        }

        public Task<IGenericResult> Written(ITestRootImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            _events.Add("written");
            Observed.Add(record);
            return Task.FromResult<IGenericResult>(GenericResult.Success());
        }
    }

    /// <summary>A placement that records what it was asked to place, and refuses when told to.</summary>
    public sealed class TestGatedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationWriteGate<ITestRootImplementationConfiguration>
    {
        private readonly List<string> _events;
        private readonly bool _admits;

        public TestGatedRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, List<string> events, bool admits)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
        {
            _events = events;
            _admits = admits;
        }

        public IGenericResult Admits(ITestRootImplementationConfiguration record)
        {
            _events.Add("gate");
            return _admits ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("gate refused"));
        }

        // A unit the test opens, as a caller that writes several members into one would.
        public Task<IGenericResult<ConfigurationWriteScope>> OpenUnit(CancellationToken cancellationToken) => BeginWriteScope(cancellationToken);

        public IGenericResult AdmitsRemoval(Guid id, string name)
        {
            _events.Add($"gate-removal:{name}");
            return _admits ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("gate refused"));
        }
    }

    public sealed class TestRenameGatedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationRenameGate
    {
        private readonly bool _admits;

        public TestRenameGatedRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool admits)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
            => _admits = admits;

        public List<(Guid Id, string StoredName, string NewName)> Asked { get; } = [];

        public Task<IGenericResult> AdmitsRename(Guid id, string storedName, string newName, CancellationToken cancellationToken = default)
        {
            Asked.Add((id, storedName, newName));
            return Task.FromResult(_admits ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("the name stays")));
        }
    }

    public sealed class TestNameGatedRootDomainProvider
        : DomainConfigurationProviderBase<ITestRootImplementationConfiguration>,
          IConfigurationNameGate<ITestRootImplementationConfiguration>
    {
        private readonly bool _admits;

        public TestNameGatedRootDomainProvider(IConfigurationGatewayProvider gatewayProvider, bool admits)
            : base(
                NullLogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>.Instance,
                gatewayProvider,
                "PlatformConfiguration",
                "pipe",
                "TestRootDomain")
            => _admits = admits;

        public List<string> Asked { get; } = [];

        public Task<IGenericResult> AdmitsName(
            ITestRootImplementationConfiguration record, string name, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Asked.Add(name);
            return Task.FromResult(_admits ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("the name is taken")));
        }
    }

    private sealed class RecordingPlacement : IConfigurationPlacement
    {
        public List<PlacementRequest> Placed { get; } = [];

        public bool Fails { get; init; }

        public List<PlacementRequest> Unplaced { get; } = [];

        public bool UnplaceFails { get; init; }

        public Task<IGenericResult> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Placed.Add(request);
            return Task.FromResult(Fails ? GenericResult.Failure(new GenericMessage("placement refused")) : GenericResult.Success());
        }

        public Task<IGenericResult> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Unplaced.Add(request);
            return Task.FromResult(UnplaceFails ? GenericResult.Failure(new GenericMessage("unplacement refused")) : GenericResult.Success());
        }

        public List<(PlacementRequest Request, Guid WorkspaceId)> Reowned { get; } = [];

        public Task<IGenericResult> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Reowned.Add((request, workspaceId));
            return Task.FromResult(GenericResult.Success());
        }

        public static readonly Guid StatedWorkspaceId = Guid.Parse("00000000-0000-0000-0000-0000000000e1");

        /// <summary>When set, every resolve of a stated place is noted here as <c>resolve</c>, beside the gateway's <c>begin</c>, so a test can see it came first.</summary>
        public List<string>? Events { get; init; }

        public List<(PlacementRequest Request, string Place)> Resolved { get; } = [];

        public bool ResolveFails { get; init; }

        public Task<IGenericResult<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
        {
            Events?.Add("resolve");
            Resolved.Add((request, place));
            return Task.FromResult(ResolveFails
                ? GenericResult<Guid>.Failure(new GenericMessage("stated place refused"))
                : GenericResult<Guid>.Success(StatedWorkspaceId));
        }

        public List<(PlacementRequest Request, Guid WorkspaceId)> PlacedIn { get; } = [];

        public bool PlaceInFails { get; init; }

        public Task<IGenericResult> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            PlacedIn.Add((request, workspaceId));
            return Task.FromResult(PlaceInFails ? GenericResult.Failure(new GenericMessage("placing in the stated place failed")) : GenericResult.Success());
        }

        public Task<IGenericResult<Fdw.Data.Abstractions.IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    [TypeOption(typeof(ConfigurationCommands), "TestOp")]
    public sealed class TestOpCommand : ConfigurationCommandBase<TestOpConfiguration>
    {
        public TestOpCommand() : base("TestOp") { }
    }

    [TypeOption(typeof(ConfigurationCommands), "TestMap")]
    public sealed class TestMapCommand : ConfigurationCommandBase<TestMapConfiguration>
    {
        public TestMapCommand() : base("TestMap") { }
    }

    /// <summary>
    /// Gateway test double that records every configuration record saved through it, so the test can
    /// assert which levels of the hierarchy were persisted.
    /// </summary>
    internal sealed class RecordingGateway : IConfigurationGateway
    {
        /// <summary>The connection this fake stands in for.</summary>
        public string ConnectionName => "PlatformConfiguration";

        /// <summary>Targets this fake was asked to invalidate, in call order.</summary>
        public List<DataStoreTarget> Invalidated { get; } = [];

        public void InvalidateCachedResults(DataStoreTarget target) => Invalidated.Add(target);

        public List<object> SavedConfigs { get; } = [];

        /// <summary>Refuse the implementation row's insert, as the database does when it cannot resolve the domain RowId.</summary>
        public bool RefuseImplementation { get; init; }

        /// <summary>Ids named by delete commands, in call order.</summary>
        public List<Guid> Deleted { get; } = [];

        /// <summary>Answer the unmapped implementation's write as replacing a prior version, so its retire runs (FDW-3587).</summary>
        public bool ReplacesUnmappedVersion { get; init; }

        /// <summary>A member the store already holds, under its domain row with RowId 1000; null when the store holds none.</summary>
        public DomainConfiguration? StoredRow { get; init; }

        /// <summary>Every retire command the provider issued, in call order.</summary>
        public List<ConfigurationRetireCommand> Retires { get; } = [];

        /// <summary>The kind of every command the provider issued, reads included, in call order (FDW-8006).</summary>
        public List<string> Issued { get; } = [];

        /// <summary>Gets the in-place updates sent, in order.</summary>
        public List<IDataCommand> Updates { get; } = [];

        /// <summary>Answer a read of the stored member only when its Id and Name conditions select it, as a store does.</summary>
        public bool FiltersByKey { get; init; }

        // The domain container owns the implementation container through the Foreign key the
        // implementation declares against the domain's Physical key, as the DDL would.
        public IReadOnlyList<IDataStore> DataStores { get; init; } = [TestRootStore()];

        /// <inheritdoc/>
        public Guid? SystemContextTenant => null;

        /// <inheritdoc/>
        public Guid? ActiveTenant => null;

        /// <summary>The rows each container's retire answers, and the version a write of the root replaces, by container (FDW-8006).</summary>
        public Dictionary<string, List<Dictionary<string, object?>>> RetiredRows { get; init; } = new(StringComparer.Ordinal);

        /// <summary>The RowId of the version a write of an operation replaces; null when an operation's write replaces none (FDW-9855).</summary>
        public int? ReplacedOperationRowId { get; init; }

        /// <summary>The field values each save command carried, by the record it saved.</summary>
        public Dictionary<object, IReadOnlyDictionary<string, object?>> SavedFields { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Whether each saved row's save read, closed and wrote over the current rows it replaces (FDW-9458), by the saved record.</summary>
        public Dictionary<object, bool> SavesReplacing { get; } = new(ReferenceEqualityComparer.Instance);

        private readonly Dictionary<object, int> _rowIds = new(ReferenceEqualityComparer.Instance);

        /// <summary>The RowId the write of <paramref name="record"/> answered with.</summary>
        public int RowIdOf(object record) => _rowIds[record];

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, CancellationToken cancellationToken = default)
            => Execute<T>(command, default(DataStoreTarget)!, cancellationToken);

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
            => Execute<T>(command, target, cancellationToken);

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            Issued.Add(command.GetType().Name);

            // An in-place update of one row answers that it changed it.
            if (typeof(T) == typeof(int) && command.GetType().Name.StartsWith("UpdateCommand", StringComparison.Ordinal))
            {
                Updates.Add(command);
                return Task.FromResult(GenericResult<T>.Success((T)(object)1));
            }

            // A read asks for a sequence: the stored member's domain row, as a record or as its column values, or nothing when the record is new.
            if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return Task.FromResult(GenericResult<T>.Success((T)Stored(typeof(T).GetGenericArguments()[0], command)));

            if (command is ConfigurationRetireCommand retire)
            {
                Retires.Add(retire);
                if (retire.KeyValues.Count > 0 && retire.KeyValues[0] is Guid id)
                {
                    Deleted.Add(id);
                    if (StoredRow is not null && id == StoredRow.Id)
                        return Task.FromResult(GenericResult<T>.Success((T)(object)new ConfigurationWriteResult([StoredKeys()], null)));
                }

                return typeof(T) == typeof(ConfigurationWriteResult) && target is not null && RetiredRows.TryGetValue(target.Container, out var rows)
                    ? Task.FromResult(GenericResult<T>.Success((T)(object)new ConfigurationWriteResult([.. rows], null)))
                    : Retired<T>();
            }

            if (RefuseImplementation && command is IConfigurationSaveCommand { InputData: TestRootConfiguration })
                return Task.FromResult(GenericResult<T>.Failure(new GenericMessage("Cannot insert the value NULL into column 'TestRootDomainRowId'")));

            // A save command exposes the saved POCO via IConfigurationSaveCommand.InputData.
            if (command is IConfigurationSaveCommand save && save.InputData is not null)
            {
                SavedConfigs.Add(save.InputData);
                SavedFields[save.InputData] = save.FieldValues;
                SavesReplacing[save.InputData] = save.ReplacesCurrent;
            }

            return Wrote<T>((command as IConfigurationSaveCommand)?.InputData);
        }

        // The stored member's rows for a read of that row type; an empty sequence for any other read, or when the store holds no member.
        private object Stored(Type element, IDataCommand command)
        {
            if (FiltersByKey && StoredRow is not null && !SelectsStoredRow(command))
                return Array.CreateInstance(element, 0);
            if (StoredRow is not null && element == typeof(DomainConfiguration))
                return new List<DomainConfiguration> { StoredRow };
            if (StoredRow is not null && element == typeof(Dictionary<string, object?>))
                return new List<Dictionary<string, object?>> { StoredKeys() };
            return Array.CreateInstance(element, 0);
        }

        private bool SelectsStoredRow(IDataCommand command)
            => command is not IQueryCommand { Filter.Root: { } root }
               || Conditions(root).All(condition => condition.PropertyName switch
               {
                   "Id" => condition.Value is Guid id && id == StoredRow!.Id,
                   "Name" => condition.Value is string name && string.Equals(name, StoredRow!.Name, StringComparison.Ordinal),
                   _ => true,
               });

        private Dictionary<string, object?> StoredKeys() => new(StringComparer.Ordinal) { ["RowId"] = 1000, ["Id"] = StoredRow!.Id };

        // A write answers with the key values of the row it wrote, as the database's OUTPUT does.
        private int _rowId;

        private Task<IGenericResult<T>> Wrote<T>(object? data)
        {
            if (typeof(T) != typeof(ConfigurationWriteResult))
                return Task.FromResult(GenericResult<T>.Success(default!));
            var written = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["RowId"] = ++_rowId,
                ["Id"] = (data as IGenericConfiguration)?.Id,
            };
            if (data is not null) _rowIds[data] = _rowId;
            IReadOnlyList<IReadOnlyDictionary<string, object?>> retired = ReplacesUnmappedVersion && data is TestUnmappedRootConfiguration
                ? [new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 0 }]
                : [];
            if (data is TestRootConfiguration && RetiredRows.TryGetValue("TestRoot", out var replaced))
                retired = [.. replaced];
            if (data is TestOpConfiguration operation && ReplacedOperationRowId is { } rowId)
                retired = [new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = rowId, ["Id"] = operation.Id }];
            return Task.FromResult(GenericResult<T>.Success((T)(object)new ConfigurationWriteResult(retired, written)));
        }

        internal static IDataStore TestRootStore()
        {
            var implementation = Container("TestRoot", [],
                [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestRootDomainRowId")]);
            var domain = Container("TestRootDomain", [Owns(implementation, "TestRootDomainRowId")],
                [Key("Physical", "RowId"), Key("Logical", "Id")]);
            return Store([domain, implementation]);
        }

        // The same store with the operation and mapping containers the cascade writes under the implementation (FDW-8006).
        internal static IDataStore TestRootStoreWithChildren()
        {
            var map = Container("TestMap", [], [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestOpRowId")]);
            var op = Container("TestOp", [Owns(map, "TestOpRowId")], [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestRootRowId")]);
            var implementation = Container("TestRoot", [Owns(op, "TestRootRowId")],
                [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestRootDomainRowId")]);
            var domain = Container("TestRootDomain", [Owns(implementation, "TestRootDomainRowId")],
                [Key("Physical", "RowId"), Key("Logical", "Id")]);

            return Store([domain, implementation, op, map]);
        }

        // The store with the operations under the implementation's durable Id, so an operation outlives the implementation's versions,
        // and the mappings under the operation's row (FDW-9855).
        internal static IDataStore TestRootStoreWithDurableOperations()
        {
            var map = Container("TestMap", [], [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestOpRowId")]);
            var op = Container("TestOp", [Owns(map, "TestOpRowId")], [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestRootId")]);
            var implementation = Container("TestRoot", [Owns(op, "TestRootId", "Id", declaredOwner: true)],
                [Key("Physical", "RowId"), Key("Logical", "Id"), Key("Foreign", "TestRootDomainRowId")]);
            var domain = Container("TestRootDomain", [Owns(implementation, "TestRootDomainRowId")],
                [Key("Physical", "RowId"), Key("Logical", "Id")]);

            return Store([domain, implementation, op, map]);
        }

        private static IDataStore Store(IReadOnlyList<IDataContainer> containers)
        {
            var path = new Mock<IDataNodePath>();
            path.Setup(p => p.Name).Returns("pipe");
            path.Setup(p => p.Containers).Returns(containers);
            path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) =>
                containers.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal)) is { } found
                    ? GenericResult<IDataContainer>.Success(found)
                    : GenericResult<IDataContainer>.Failure(new GenericMessage($"No container '{name}'")));
            foreach (var container in containers)
                Mock.Get(container).Setup(c => c.Parent).Returns(path.Object);
            var store = new Mock<IDataStore>();
            store.Setup(s => s.Name).Returns("PlatformConfiguration");
            store.Setup(s => s.Path(It.IsAny<string>())).Returns(GenericResult<IDataNodePath>.Success(path.Object));
            store.Setup(s => s.Paths).Returns([path.Object]);
            return store.Object;
        }

        private static IDataContainer Container(string name, IReadOnlyList<ReferencingKeyBinding> referencing, IReadOnlyList<IContainerKey> keys)
        {
            var container = new Mock<IDataContainer>();
            container.Setup(c => c.Name).Returns(name);
            container.Setup(c => c.Keys).Returns(keys);
            container.Setup(c => c.ReferencingKeys).Returns(GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(referencing));
            return container.Object;
        }

        // The key the owned container declares, naming the owner's key it references: its Physical key (RowId) unless stated. A key that
        // references the owner's Id holds the child only when it is declared the owner key (FDW-4240).
        private static ReferencingKeyBinding Owns(IDataContainer owned, string foreignKeyColumn, string referencedColumn = "RowId", bool declaredOwner = false)
        {
            var referenced = new Mock<IDataField>();
            referenced.Setup(f => f.Name).Returns(referencedColumn);
            return new ReferencingKeyBinding(Key("Foreign", foreignKeyColumn, referenced.Object, declaredOwner), owned);
        }

        private static IContainerKey Key(string keyType, string column, IDataField? referenced = null, bool declaredOwner = false)
        {
            var local = new Mock<IDataField>();
            local.Setup(f => f.Name).Returns(column);
            var keyField = new Mock<IContainerKeyField>();
            keyField.Setup(k => k.LocalField).Returns(local.Object);
            keyField.Setup(k => k.ReferencedField).Returns(referenced);
            KeyTypeBase type = keyType switch
            {
                "Physical" => new PhysicalKeyType(),
                "Logical" => new LogicalKeyType(),
                "Foreign" => new ForeignKeyType(),
                _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, "unsupported key type in test"),
            };
            var key = new Mock<IContainerKey>();
            key.Setup(k => k.KeyType).Returns(type);
            key.Setup(k => k.KeyName).Returns($"{keyType}_{column}");
            key.Setup(k => k.IsOwner).Returns(declaredOwner);
            key.Setup(k => k.KeyFields).Returns([keyField.Object]);
            return key.Object;
        }

        private static Task<IGenericResult<T>> Retired<T>()
            => Task.FromResult(GenericResult<T>.Success(typeof(T) == typeof(ConfigurationWriteResult)
                ? (T)(object)new ConfigurationWriteResult([], null)
                : default!));

        public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            // The cascade routes child saves through the non-generic Execute — record them too.
            if (command is IConfigurationSaveCommand save && save.InputData is not null)
                SavedConfigs.Add(save.InputData);
            return Task.FromResult<IGenericResult>(GenericResult.Success());
        }

        public Task<IGenericResult<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IEnumerable<object>>.Success(Array.Empty<object>()));

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("DataSet routing not supported in RecordingGateway test double")));

        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();


        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();

        /// <summary>When set, every unit this gateway opens is noted here as <c>begin</c>, so a test can order it against what a provider does around it.</summary>
        public List<string>? Events { get; init; }

        public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
        {
            Events?.Add("begin");
            return Task.FromResult(GenericResult<IDataGatewayTransaction>.Success(Transaction));
        }

        public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("Vectorized commands not supported in RecordingGateway test double")));

        // Held so a test can assert whether the unit was committed or abandoned.
        public RecordingTransaction Transaction => _transaction ??= new RecordingTransaction(this);

        private RecordingTransaction? _transaction;

        // The fixture addresses every call; a gateway's generic command surface carries no address,
        // so nothing here routes one and reaching these would be the test lying about the seam.
        string IPlatformService.Id => "RecordingGateway";

        string IPlatformService.ServiceType => "DataGateway";

        bool IPlatformService.IsAvailable => true;

        Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

        Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");
    }

    /// <summary>
    /// Gateway test double that answers the domain read with one supplied row and every other read
    /// with nothing, so the missing-implementation path is exercised without a schema tree.
    /// </summary>
    private sealed class HeaderReturningGateway : IConfigurationGateway
    {
        /// <summary>The connection this fake stands in for.</summary>
        public string ConnectionName => "PlatformConfiguration";

        /// <summary>Targets this fake was asked to invalidate, in call order.</summary>
        public List<DataStoreTarget> Invalidated { get; } = [];

        public void InvalidateCachedResults(DataStoreTarget target) => Invalidated.Add(target);

        private readonly IReadOnlyList<DomainConfiguration> _rows;

        public HeaderReturningGateway(params DomainConfiguration[] rows) => _rows = rows;

        /// <summary>Answers a domain read with only the rows its Id and Name conditions select, as a store does.</summary>
        public bool FiltersByKey { get; init; }

        private bool Selects(IDataCommand command, DomainConfiguration row)
            => !FiltersByKey
               || command is not IQueryCommand { Filter.Root: { } root }
               || Conditions(root).All(condition => condition.PropertyName switch
               {
                   "Id" => condition.Value is Guid id && id == row.Id,
                   "Name" => condition.Value is string name && string.Equals(name, row.Name, StringComparison.Ordinal),
                   _ => true,
               });

        /// <summary>The schema tree the gateway reaches; a write needs the domain container in it, and a read test that answers rows alone leaves it empty.</summary>
        public IReadOnlyList<IDataStore> DataStores { get; init; } = [];

        /// <inheritdoc/>
        public Guid? SystemContextTenant => null;

        /// <inheritdoc/>
        public Guid? ActiveTenant => null;

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, CancellationToken cancellationToken = default)
            => Execute<T>(command, default(DataStoreTarget)!, cancellationToken);

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
            => Execute<T>(command, target, cancellationToken);

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(IEnumerable<DomainConfiguration>))
                return Task.FromResult(GenericResult<T>.Success((T)(object)_rows.Where(row => Selects(command, row)).ToList()));

            if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return Task.FromResult(GenericResult<T>.Success((T)(object)Array.CreateInstance(typeof(T).GetGenericArguments()[0], 0)));

            return Task.FromResult(GenericResult<T>.Success(default!));
        }

        public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult>(GenericResult.Success());

        public Task<IGenericResult<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IEnumerable<object>>.Success(Array.Empty<object>()));

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("DataSet routing not supported in HeaderReturningGateway test double")));

        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();


        public Task<IGenericResult<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => throw new System.NotImplementedException();

        public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IDataGatewayTransaction>.Success(Transaction));

        public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("Vectorized commands not supported in HeaderReturningGateway test double")));

        // Held so a test can assert whether the unit was committed or abandoned.
        public RecordingTransaction Transaction => _transaction ??= new RecordingTransaction(this);

        private RecordingTransaction? _transaction;

        // The fixture addresses every call; a gateway's generic command surface carries no address,
        // so nothing here routes one and reaching these would be the test lying about the seam.
        string IPlatformService.Id => "HeaderReturningGateway";

        string IPlatformService.ServiceType => "DataGateway";

        bool IPlatformService.IsAvailable => true;

        Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

        Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");
    }

    internal static AnyConnectionGateways GatewayProviderFor(IConfigurationGateway gateway)
        => new AnyConnectionGateways(gateway);

    internal sealed class AnyConnectionGateways : IConfigurationGatewayProvider
    {
        private readonly IConfigurationGateway _gateway;

        public AnyConnectionGateways(IConfigurationGateway gateway) => _gateway = gateway;

        public int KeyChunkSize => 1000;

        public IGenericResult<IConfigurationGateway> Get(string connectionName)
            => GenericResult<IConfigurationGateway>.Success(_gateway);

        public IGenericResult Register(IConfigurationGateway gateway) => GenericResult.Success();
    }
}
