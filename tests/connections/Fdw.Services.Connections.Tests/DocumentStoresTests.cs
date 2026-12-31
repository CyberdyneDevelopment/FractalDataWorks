using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Abstractions.Commands;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// Tests for <see cref="DocumentStores"/> (FDW-1581): an organization's store is the granted connection narrowed to the grant's folder plus
/// the assignment's base folder, and every missing link in the chain is a clear refusal.
/// </summary>
public sealed class DocumentStoresTests
{
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Legal = new("44444444-0000-0000-0000-000000000002");
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid GrantId = new("55555555-0000-0000-0000-000000000001");
    private static readonly Guid ArchiveGrantId = new("55555555-0000-0000-0000-000000000002");
    private static readonly Guid OldAssignment = new("66666666-0000-0000-0000-000000000001");
    private static readonly Guid NewAssignment = new("66666666-0000-0000-0000-000000000002");

    private sealed class Rig
    {
        public Mock<IConnectionAssignmentConfigurationProvider> Assignments { get; } = new();
        public Mock<IConnectionGrantConfigurationProvider> Grants { get; } = new();
        public Mock<IDocumentConnectionProvider> Connections { get; } = new();
        public Mock<IDocumentConnection> Connection { get; } = new();
        public List<ConnectionAssignmentImplementationConfiguration> Assigned { get; } = [];
        public List<ConnectionGrantImplementationConfiguration> Granted { get; } = [];

        public Rig()
        {
            Assignments.Setup(a => a.Find(It.IsAny<Func<ConnectionAssignmentImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<ConnectionAssignmentImplementationConfiguration, bool> predicate, CancellationToken _) =>
                    Task.FromResult(Result<IReadOnlyList<ConnectionAssignmentImplementationConfiguration>>.Succeeded([.. Assigned.Where(predicate)])));
            Grants.Setup(g => g.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns((Guid id, CancellationToken _) =>
                    Task.FromResult(Granted.FirstOrDefault(grant => grant.Id == id) is { } found
                        ? Result<IConnectionGrantImplementationConfiguration>.Succeeded(found)
                        : Result<IConnectionGrantImplementationConfiguration>.NoValue()));
            Assignments.Setup(a => a.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns((Guid id, CancellationToken _) =>
                    Task.FromResult(Assigned.FirstOrDefault(assignment => assignment.Id == id) is { } found
                        ? Result<IConnectionAssignmentImplementationConfiguration>.Succeeded(found)
                        : Result<IConnectionAssignmentImplementationConfiguration>.NoValue()));
            Connections.Setup(c => c.Get("rayburn-files", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDocumentConnection>.Succeeded(Connection.Object));
        }

        public Rig Assign(Guid organization, string purpose, string? baseFolder, Guid? grant = null)
        {
            Assigned.Add(new ConnectionAssignmentImplementationConfiguration { OrganizationId = organization, Purpose = purpose, GrantId = grant ?? GrantId, BaseFolder = baseFolder });
            return this;
        }

        public Rig Assign(Guid id, Guid organization, Guid grant, string? baseFolder, DateTimeOffset? supersededAt)
        {
            Assigned.Add(new ConnectionAssignmentImplementationConfiguration
            {
                Id = id, OrganizationId = organization, Purpose = "Documents", GrantId = grant, BaseFolder = baseFolder, SupersededAt = supersededAt,
            });
            return this;
        }

        public Rig Grant(string? folder, string connection = "rayburn-files", Guid? id = null)
        {
            Granted.Add(new ConnectionGrantImplementationConfiguration { Id = id ?? GrantId, GranteeTenantId = Rayburn, ConnectionName = connection, Purpose = "Documents", FolderPath = folder });
            return this;
        }

        // Finance stored files under the rayburn grant, then was moved to the archive grant: the old assignment is superseded.
        public Rig Moved() =>
            Grant("rayburn").Grant("archive", id: ArchiveGrantId)
                .Assign(OldAssignment, Finance, GrantId, "finance", DateTimeOffset.UnixEpoch)
                .Assign(NewAssignment, Finance, ArchiveGrantId, "finance", null);

        public Func<DeleteCommand?> CaptureDeletes()
        {
            DeleteCommand? sent = null;
            Connection.Setup(c => c.Execute(It.IsAny<IDocumentCommand<bool>>(), It.IsAny<CancellationToken>()))
                .Callback((IDocumentCommand<bool> command, CancellationToken _) => sent = command as DeleteCommand)
                .ReturnsAsync(Result<bool>.Succeeded(true));
            return () => sent;
        }

        public DocumentStores Stores() =>
            new(Assignments.Object, Grants.Object, Connections.Object, null, NullLogger<DocumentStores>.Instance);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task FinancesStoreCanOnlyReachTheGrantsFolderPlusItsBase()
    {
        var rig = new Rig().Grant("rayburn").Assign(Finance, "Documents", "finance");
        DeleteCommand? sent = null;
        rig.Connection.Setup(c => c.Execute(It.IsAny<IDocumentCommand<bool>>(), It.IsAny<CancellationToken>()))
            .Callback((IDocumentCommand<bool> command, CancellationToken _) => sent = command as DeleteCommand)
            .ReturnsAsync(Result<bool>.Succeeded(true));

        var store = await rig.Stores().For(Finance, "documents", TestContext.Current.CancellationToken);
        await store.ShouldHaveSucceeded().Execute(new DeleteCommand(DocumentPath.Parse("contracts/a.pdf", NullLogger.Instance).ShouldHaveSucceeded()), TestContext.Current.CancellationToken);

        store.IsSuccess.ShouldBeTrue();
        sent.ShouldNotBeNull().Path.Value.ShouldBe("rayburn/finance/contracts/a.pdf");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantWithNoFolderAndAnAssignmentWithNoBaseGiveTheWholeConnection()
    {
        var rig = new Rig().Grant(null).Assign(Finance, "Documents", null);
        GetInfoCommand? sent = null;
        rig.Connection.Setup(c => c.Execute(It.IsAny<IDocumentCommand<Fdw.Documents.Abstractions.DocumentInfo>>(), It.IsAny<CancellationToken>()))
            .Callback((IDocumentCommand<Fdw.Documents.Abstractions.DocumentInfo> command, CancellationToken _) => sent = command as GetInfoCommand)
            .ReturnsAsync(Result<Fdw.Documents.Abstractions.DocumentInfo>.Succeeded(new Fdw.Documents.Abstractions.DocumentInfo(
                DocumentPath.Parse("a.pdf", NullLogger.Instance).ShouldHaveSucceeded(), 1, null, DateTimeOffset.UnixEpoch, null, null, new Dictionary<string, string>())));

        var store = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);
        await store.ShouldHaveSucceeded().Execute(new GetInfoCommand(DocumentPath.Parse("a.pdf", NullLogger.Instance).ShouldHaveSucceeded()), TestContext.Current.CancellationToken);

        sent.ShouldNotBeNull().Path.Value.ShouldBe("a.pdf");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOrganizationWithNoAssignmentIsRefusedAndNeverGivenAnotherOnesStore()
    {
        var rig = new Rig().Grant("rayburn").Assign(Finance, "Documents", "finance");

        var legal = await rig.Stores().For(Legal, "Documents", TestContext.Current.CancellationToken);
        var otherPurpose = await rig.Stores().For(Finance, "Images", TestContext.Current.CancellationToken);

        legal.IsSuccess.ShouldBeFalse();
        otherPurpose.IsSuccess.ShouldBeFalse();
        rig.Connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAssignmentWhoseGrantIsGoneIsRefused()
    {
        var rig = new Rig().Assign(Finance, "Documents", "finance");

        var result = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Theory]
    [InlineData("rayburn/../legal", null)]
    [InlineData("rayburn", "../legal")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AFolderThatClimbsIsRefusedWhereverItIsStated(string? grantFolder, string? baseFolder)
    {
        var rig = new Rig().Grant(grantFolder).Assign(Finance, "Documents", baseFolder);

        var result = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AConnectionThatCannotBeOpenedAndAMissingPurposeAreRefused()
    {
        var rig = new Rig().Grant("rayburn", connection: "gone").Assign(Finance, "Documents", null);
        rig.Connections.Setup(c => c.Get("gone", It.IsAny<CancellationToken>())).ReturnsAsync((Result<IDocumentConnection>)Failure.From(new GenericMessage("no such connection")));

        var closed = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);
        var blank = await rig.Stores().For(Finance, "  ", TestContext.Current.CancellationToken);

        closed.IsSuccess.ShouldBeFalse();
        blank.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AFileStoredBeforeTheOrganizationMovedStillReadsThroughTheAssignmentItWasStoredUnder()
    {
        var rig = new Rig().Moved();
        var sent = rig.CaptureDeletes();
        var file = DocumentPath.Parse("contracts/a.pdf", NullLogger.Instance).ShouldHaveSucceeded();

        var stored = await rig.Stores().Stored(Finance, OldAssignment, TestContext.Current.CancellationToken);
        await stored.ShouldHaveSucceeded().Execute(new DeleteCommand(file), TestContext.Current.CancellationToken);

        stored.ShouldHaveSucceeded().StoredUnder.ShouldBe(OldAssignment);
        sent().ShouldNotBeNull().Path.Value.ShouldBe("rayburn/finance/contracts/a.pdf");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NewFilesGoToTheAssignmentInForceAndTheStoreNamesIt()
    {
        var rig = new Rig().Moved();
        var sent = rig.CaptureDeletes();

        var current = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);
        await current.ShouldHaveSucceeded().Execute(new DeleteCommand(DocumentPath.Parse("contracts/b.pdf", NullLogger.Instance).ShouldHaveSucceeded()), TestContext.Current.CancellationToken);

        current.ShouldHaveSucceeded().StoredUnder.ShouldBe(NewAssignment);
        sent().ShouldNotBeNull().Path.Value.ShouldBe("archive/finance/contracts/b.pdf");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnotherOrganizationsAssignmentIsRefusedAndNoConnectionIsOpened()
    {
        var rig = new Rig().Moved();

        var result = await rig.Stores().Stored(Legal, OldAssignment, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.Connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAssignmentThatDoesNotExistIsRefusedNeverReplacedByTheCurrentStore()
    {
        var rig = new Rig().Moved();

        var result = await rig.Stores().Stored(Finance, Guid.Parse("66666666-0000-0000-0000-0000000000ff"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        rig.Connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAssignmentWhoseReadFailsIsRefusedWithTheReadsOwnCodeAndNotAsNotFound()
    {
        var rig = new Rig().Moved();
        rig.Assignments.Setup(a => a.Get(OldAssignment, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Result<IConnectionAssignmentImplementationConfiguration>)Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        var result = await rig.Stores().Stored(Finance, OldAssignment, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        rig.Connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantWhoseReadFailsIsRefusedWithTheReadsOwnCodeAndAGrantThatIsNotThereKeepsItsOwnRefusal()
    {
        var failing = new Rig().Grant("rayburn").Assign(Finance, "Documents", "finance");
        failing.Grants.Setup(g => g.Get(GrantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Result<IConnectionGrantImplementationConfiguration>)Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));
        var absent = new Rig().Assign(Finance, "Documents", "finance");

        var failed = await failing.Stores().For(Finance, "documents", TestContext.Current.CancellationToken);
        var missing = await absent.Stores().For(Finance, "documents", TestContext.Current.CancellationToken);

        failed.IsFailure.ShouldBeTrue();
        failed.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        missing.IsFailure.ShouldBeTrue();
        missing.FirstFailureMessage().ShouldNotBeNull().Code.ShouldNotBe("FDW-90021");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AnUnassignedOrganizationHasNoStoreForNewFilesButStillReadsItsOldOnes()
    {
        var rig = new Rig().Grant("rayburn").Assign(OldAssignment, Finance, GrantId, "finance", DateTimeOffset.UnixEpoch);

        var current = await rig.Stores().For(Finance, "Documents", TestContext.Current.CancellationToken);
        var stored = await rig.Stores().Stored(Finance, OldAssignment, TestContext.Current.CancellationToken);

        current.IsSuccess.ShouldBeFalse();
        stored.IsSuccess.ShouldBeTrue();
    }
}
