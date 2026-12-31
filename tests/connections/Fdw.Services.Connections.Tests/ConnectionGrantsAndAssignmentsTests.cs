using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Documents.Records.Abstractions.Capabilities;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// Tests for <see cref="ConnectionGrants"/> and <see cref="ConnectionAssignments"/> (FDW-1581): a tenant cannot assign a connection it was
/// not granted, a base folder cannot climb out of the grant, a grant in use is kept, and a refusal writes nothing.
/// An assignment is superseded, never written over or deleted (FDW-3396).
/// </summary>
public sealed class ConnectionGrantsAndAssignmentsTests
{
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Acme = new("11111111-0000-0000-0000-000000000004");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid GrantId = new("55555555-0000-0000-0000-000000000001");

    private static GenericMessage Fail(string reason) => new(reason);

    private sealed class Rig
    {
        public Mock<IOrganizationScope> Scope { get; } = new();
        public Mock<IConnectionGrantConfigurationProvider> Grants { get; } = new();
        public Mock<IConnectionAssignmentConfigurationProvider> Assignments { get; } = new();
        public Mock<IAdministeredConnectionProvider> Connections { get; } = new();
        public Mock<ITenantProvider> Tenants { get; } = new();
        public List<ConnectionGrantImplementationConfiguration> Granted { get; } = [];
        public List<ConnectionAssignmentImplementationConfiguration> Assigned { get; } = [];

        public Rig()
        {
            Scope.Setup(s => s.TenantOf(It.IsAny<string>(), Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Rayburn));
            Grants.Setup(g => g.Get(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IReadOnlyList<IConnectionGrantImplementationConfiguration>>.Succeeded([.. Granted]));
            Grants.Setup(g => g.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns((Guid id, CancellationToken _) => Task.FromResult(Granted.FirstOrDefault(grant => grant.Id == id) is { } found
                    ? Result<IConnectionGrantImplementationConfiguration>.Succeeded(found)
                    : Result<IConnectionGrantImplementationConfiguration>.NoValue()));
            Grants.Setup(g => g.Save(It.IsAny<ConnectionGrantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((ConnectionGrantImplementationConfiguration saved, string _, string _, string _, CancellationToken _) =>
                {
                    saved.Id = GrantId;
                    Granted.Add(saved);
                })
                .ReturnsAsync(Result.Succeeded());
            Grants.Setup(g => g.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Assignments.Setup(a => a.Get(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IReadOnlyList<IConnectionAssignmentImplementationConfiguration>>.Succeeded([.. Assigned]));
            Assignments.Setup(a => a.Find(It.IsAny<Func<ConnectionAssignmentImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<ConnectionAssignmentImplementationConfiguration, bool> predicate, CancellationToken _) =>
                    Task.FromResult(Result<IReadOnlyList<ConnectionAssignmentImplementationConfiguration>>.Succeeded([.. Assigned.Where(predicate)])));
            Assignments.Setup(a => a.Save(It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Succeeded());
            Assignments.Setup(a => a.Supersede(It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Succeeded());
            Assignments.Setup(a => a.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Connections.Setup(c => c.Get("rayburn-files", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IGenericConnection>.Succeeded(Mock.Of<IDocumentConnection>()));
            Connections.Setup(c => c.Get("elsewhere", It.IsAny<CancellationToken>())).ReturnsAsync((Result<IGenericConnection>)Failure.From(Fail("no such connection")));

            // A DocumentRecord connection that writes revisions atomically, and one that does not (FDW-3673).
            var records = new Mock<IDocumentRecordConnection>();
            records.Setup(c => c.RecordCapabilities).Returns([DocumentRecordCapabilities.ByName("AtomicRevisionWrites")]);
            Connections.Setup(c => c.Get("rayburn-records", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IGenericConnection>.Succeeded(records.Object));
            var unsafeRecords = new Mock<IDocumentRecordConnection>();
            unsafeRecords.Setup(c => c.RecordCapabilities).Returns([]);
            Connections.Setup(c => c.Get("loose-records", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IGenericConnection>.Succeeded(unsafeRecords.Object));
            Tenants.Setup(t => t.Get(Rayburn, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(Mock.Of<ITenant>()));
            Tenants.Setup(t => t.Get(Acme, It.IsAny<CancellationToken>())).ReturnsAsync((Result<ITenant>)Failure.From(Fail("no such tenant")));
        }

        public ConnectionGrants GrantsService() =>
            new(Grants.Object, Assignments.Object, Connections.Object, Tenants.Object, NullLogger<ConnectionGrants>.Instance);

        public ConnectionAssignments AssignmentsService() =>
            new(Scope.Object, Assignments.Object, Grants.Object, NullLogger<ConnectionAssignments>.Instance);

        public Rig GrantHeld(Guid tenant, string purpose = "Documents")
        {
            Granted.Add(new ConnectionGrantImplementationConfiguration
            {
                Id = GrantId, Name = $"{tenant}:{purpose}:rayburn-files", GranteeTenantId = tenant, ConnectionName = "rayburn-files", Purpose = purpose, FolderPath = "rayburn",
            });
            return this;
        }

        public void NothingGranted() =>
            Grants.Verify(g => g.Save(It.IsAny<ConnectionGrantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        public void NothingAssigned()
        {
            Assignments.Verify(a => a.Save(It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assignments.Verify(a => a.Supersede(It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AConnectionIsGrantedToATenantForAPurposeWithAFolder()
    {
        var rig = new Rig();

        var result = await rig.GrantsService().Grant(Rayburn, "rayburn-files", "Documents", "rayburn", true, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().FolderPath.ShouldBe("rayburn");
        result.ShouldHaveSucceeded().MayRegisterOwn.ShouldBeTrue();
        result.ShouldHaveSucceeded().Id.ShouldBe(GrantId);
        rig.Grants.Verify(g => g.Save(
            It.Is<ConnectionGrantImplementationConfiguration>(c => c.GranteeTenantId == Rayburn && c.Purpose == "Documents" && c.FolderPath == "rayburn"),
            "ConnectionGrant", "ConnectionGrant", $"{Rayburn}:Documents:rayburn-files", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("rayburn-files", "Documents", "../legal")]
    [InlineData("", "Documents", null)]
    [InlineData("rayburn-files", "  ", null)]
    [InlineData("elsewhere", "Documents", null)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantWithABadFolderNoNameNoPurposeOrNoDocumentConnectionIsRefused(string connection, string purpose, string? folder)
    {
        var rig = new Rig();

        var result = await rig.GrantsService().Grant(Rayburn, connection, purpose, folder, false, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.NothingGranted();
    }

    [Theory]
    [InlineData("rayburn-files", "Invoices", null)]
    [InlineData("rayburn-files", "DocumentRecords", null)]
    [InlineData("loose-records", "DocumentRecords", null)]
    [InlineData("rayburn-records", "Documents", null)]
    [InlineData("rayburn-records", "DocumentRecords", "records")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnUnknownPurposeAConnectionThatDoesNotFitItOrAFolderItTakesNoneOfIsRefused(string connection, string purpose, string? folder)
    {
        var rig = new Rig();

        var result = await rig.GrantsService().Grant(Rayburn, connection, purpose, folder, false, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.NothingGranted();
    }

    [Theory]
    [InlineData("DocumentRecords")]
    [InlineData("documentrecords")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADocumentRecordConnectionThatWritesRevisionsAtomicallyIsGrantedForDocumentRecords(string purpose)
    {
        var rig = new Rig();

        var result = await rig.GrantsService().Grant(Rayburn, "rayburn-records", purpose, null, false, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantThatDoesNotExistAndADuplicateGrantAreRefused()
    {
        var rig = new Rig().GrantHeld(Rayburn);

        var noTenant = await rig.GrantsService().Grant(Acme, "rayburn-files", "Documents", null, false, TestContext.Current.CancellationToken);
        var duplicate = await rig.GrantsService().Grant(Rayburn, "rayburn-files", "DOCUMENTS", null, false, TestContext.Current.CancellationToken);

        noTenant.IsSuccess.ShouldBeFalse();
        duplicate.IsSuccess.ShouldBeFalse();
        rig.NothingGranted();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantInUseIsKeptAndAFreeOneIsTakenBack()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration { OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId });

        var kept = await rig.GrantsService().Revoke(Rayburn, "rayburn-files", "Documents", TestContext.Current.CancellationToken);
        rig.Assigned.Clear();
        var taken = await rig.GrantsService().Revoke(Rayburn, "rayburn-files", "Documents", TestContext.Current.CancellationToken);

        kept.IsSuccess.ShouldBeFalse();
        taken.IsSuccess.ShouldBeTrue();
        rig.Grants.Verify(g => g.Delete($"{Rayburn}:Documents:rayburn-files", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantsOrganizationIsAssignedItsTenantsGrantWithABaseFolder()
    {
        var rig = new Rig().GrantHeld(Rayburn);

        var result = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, "finance", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ConnectionName.ShouldBe("rayburn-files");
        result.ShouldHaveSucceeded().FolderPath.ShouldBe("rayburn");
        result.ShouldHaveSucceeded().BaseFolder.ShouldBe("finance");
        rig.Assignments.Verify(a => a.Save(
            It.Is<ConnectionAssignmentImplementationConfiguration>(c => c.OrganizationId == Finance && c.GrantId == GrantId && c.BaseFolder == "finance"),
            "ConnectionAssignment", "ConnectionAssignment", It.Is<string>(name => name.StartsWith($"{Finance}:Documents:", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantCannotAssignAConnectionItWasNotGranted()
    {
        var rig = new Rig().GrantHeld(Acme);

        var result = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, null, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.NothingAssigned();
    }

    [Theory]
    [InlineData("../legal")]
    [InlineData("finance/../../legal")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ABaseFolderThatClimbsOutOfTheGrantIsRefused(string baseFolder)
    {
        var rig = new Rig().GrantHeld(Rayburn);

        var result = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, baseFolder, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.NothingAssigned();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantForAnotherPurposeAnUnknownGrantAndAnOrganizationTheCallerMayNotAdministerAreRefused()
    {
        var rig = new Rig().GrantHeld(Rayburn, "Images");
        var legal = new Guid("44444444-0000-0000-0000-000000000002");
        rig.Scope.Setup(s => s.TenantOf(It.IsAny<string>(), legal, It.IsAny<CancellationToken>())).ReturnsAsync((Result<Guid>)Failure.From(Fail("not acting in Legal")));

        var purpose = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, null, TestContext.Current.CancellationToken);
        var unknown = await rig.AssignmentsService().Assign(Finance, "Images", Guid.NewGuid(), null, TestContext.Current.CancellationToken);
        var notYours = await rig.AssignmentsService().Assign(legal, "Images", GrantId, null, TestContext.Current.CancellationToken);

        purpose.IsSuccess.ShouldBeFalse();
        unknown.IsSuccess.ShouldBeFalse();
        notYours.IsSuccess.ShouldBeFalse();
        rig.NothingAssigned();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ASecondAssignmentForThePurposeSupersedesTheFirstWhichKeepsItsNameAndId()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        var first = new Guid("66666666-0000-0000-0000-000000000001");
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration
        {
            Id = first, Name = $"{Finance}:documents", OrganizationId = Finance, Purpose = "documents", GrantId = GrantId, BaseFolder = "old",
        });

        var result = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, "finance", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        rig.Assignments.Verify(a => a.Supersede(
            It.Is<ConnectionAssignmentImplementationConfiguration>(old => old.Id == first && old.Name == $"{Finance}:documents" && old.BaseFolder == "old" && old.SupersededAt != null),
            It.Is<ConnectionAssignmentImplementationConfiguration>(next => next.Name.StartsWith($"{Finance}:Documents:", StringComparison.Ordinal)
                && next.BaseFolder == "finance" && next.SupersededAt == null),
            It.IsAny<CancellationToken>()), Times.Once);
        rig.Assignments.Verify(a => a.Save(It.IsAny<ConnectionAssignmentImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AssigningTheGrantAndBaseFolderAlreadyInForceWritesNothing()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration { Name = $"{Finance}:Documents", OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, BaseFolder = "finance" });

        var result = await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, "finance", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().BaseFolder.ShouldBe("finance");
        rig.NothingAssigned();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ASupersededAssignmentIsNotInForceSoTheNextAssignmentIsANewOne()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration
        {
            Name = $"{Finance}:Documents", OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, BaseFolder = "finance", SupersededAt = DateTimeOffset.UnixEpoch,
        });

        var listed = await rig.AssignmentsService().List(Finance, TestContext.Current.CancellationToken);
        await rig.AssignmentsService().Assign(Finance, "Documents", GrantId, "finance", TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().ShouldNotBeNull().ShouldBeEmpty();
        rig.Assignments.Verify(a => a.Save(
            It.Is<ConnectionAssignmentImplementationConfiguration>(c => c.SupersededAt == null),
            "ConnectionAssignment", "ConnectionAssignment", It.Is<string>(name => name.StartsWith($"{Finance}:Documents:", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AnAssignmentIsTakenAwayAndOneThatIsNotThereIsReported()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration { Name = $"{Finance}:Documents", OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, BaseFolder = "finance" });

        var removed = await rig.AssignmentsService().Unassign(Finance, "Documents", TestContext.Current.CancellationToken);
        rig.Assigned.Clear();
        var missing = await rig.AssignmentsService().Unassign(Finance, "Documents", TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue();
        removed.ShouldHaveSucceeded().BaseFolder.ShouldBe("finance");
        missing.IsSuccess.ShouldBeFalse();
        rig.Assignments.Verify(a => a.Save(
            It.Is<ConnectionAssignmentImplementationConfiguration>(c => c.BaseFolder == "finance" && c.SupersededAt != null),
            "ConnectionAssignment", "ConnectionAssignment", $"{Finance}:Documents", It.IsAny<CancellationToken>()), Times.Once);
        rig.Assignments.Verify(a => a.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-10708: a grant that cannot be read is not one that is gone.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AGrantThatCannotBeReadFailsTheListAndIsInTheMessagesOfATakeAway()
    {
        var rig = new Rig();
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration { Name = $"{Finance}:Documents", OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, BaseFolder = "finance" });
        rig.Grants.Setup(g => g.Get(GrantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Result<IConnectionGrantImplementationConfiguration>)Failure.From(Fail("the grants cannot be read")));

        var listed = await rig.AssignmentsService().List(Finance, TestContext.Current.CancellationToken);
        var removed = await rig.AssignmentsService().Unassign(Finance, "Documents", TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeTrue();
        listed.Messages.Select(message => message.Message).ShouldContain("the grants cannot be read");
        removed.ShouldHaveSucceeded().ConnectionName.ShouldBeNull();
        removed.Messages.Select(message => message.Message).ShouldContain("the grants cannot be read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AnAssignmentWhoseGrantIsGoneIsListedWithoutItsConnection()
    {
        var rig = new Rig();
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration { Name = $"{Finance}:Documents", OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, BaseFolder = "finance" });

        var listed = await rig.AssignmentsService().List(Finance, TestContext.Current.CancellationToken);

        var view = listed.ShouldHaveSucceeded().ShouldHaveSingleItem();
        view.ConnectionName.ShouldBeNull();
        view.BaseFolder.ShouldBe("finance");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantUsedOnlyByASupersededAssignmentIsKeptSoItsFilesStillRead()
    {
        var rig = new Rig().GrantHeld(Rayburn);
        rig.Assigned.Add(new ConnectionAssignmentImplementationConfiguration
        {
            OrganizationId = Finance, Purpose = "Documents", GrantId = GrantId, SupersededAt = DateTimeOffset.UnixEpoch,
        });

        var kept = await rig.GrantsService().Revoke(Rayburn, "rayburn-files", "Documents", TestContext.Current.CancellationToken);

        kept.IsSuccess.ShouldBeFalse();
        rig.Grants.Verify(g => g.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task EachAssignmentRouteAsksForTheRightItNeedsAtTheOrganizationsScope()
    {
        var rig = new Rig();
        var legal = new Guid("44444444-0000-0000-0000-000000000002");
        rig.Scope.Setup(s => s.TenantOf(It.IsAny<string>(), legal, It.IsAny<CancellationToken>())).ReturnsAsync((Result<Guid>)Failure.From(Fail("refused for Legal")));
        var service = rig.AssignmentsService();

        await service.Assign(legal, "Images", GrantId, null, TestContext.Current.CancellationToken);
        await service.Unassign(legal, "Images", TestContext.Current.CancellationToken);
        await service.List(legal, TestContext.Current.CancellationToken);

        rig.Scope.Verify(s => s.TenantOf(OrganizationRights.Write, legal, It.IsAny<CancellationToken>()), Times.Exactly(2));
        rig.Scope.Verify(s => s.TenantOf(OrganizationRights.Read, legal, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ADocumentRecordsAssignmentTakesNoBaseFolder()
    {
        var rig = new Rig().GrantHeld(Rayburn, "DocumentRecords");

        var withFolder = await rig.AssignmentsService().Assign(Finance, "DocumentRecords", GrantId, "finance", TestContext.Current.CancellationToken);
        rig.NothingAssigned();
        var withoutFolder = await rig.AssignmentsService().Assign(Finance, "DocumentRecords", GrantId, null, TestContext.Current.CancellationToken);

        withFolder.IsSuccess.ShouldBeFalse();
        withoutFolder.IsSuccess.ShouldBeTrue(withoutFolder.CurrentMessage);
    }
}
