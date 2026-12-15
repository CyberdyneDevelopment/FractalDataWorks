using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records.Tests;

/// <summary>
/// Tests for the widened requirement seam of FDW's document record store (FDW-9032): each new call reaches the organization's DocumentRecord
/// connection as its command, a call for another organization is refused, and a command with a problem is refused before it is sent.
/// </summary>
public sealed class ConnectionRequirementsTests
{
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Legal = new("44444444-0000-0000-0000-000000000002");

    private sealed record Requirement(Guid Id, Guid? RuleId, string Status) : IRecordRequirement
    {
        public Guid RecordId { get; } = Guid.CreateVersion7();
        public string ExpectedDocumentType => "Lease";
        public Guid? SatisfiedBy => null;
        public DateTimeOffset? DueDate => null;
    }

    private sealed record Step(Guid Id, Guid RequirementId) : IRequirementEvent
    {
        public string Outcome => "Approved";
        public string? Comment => null;
        public Guid? ByUserId => null;
        public string By => "Pat";
        public DateTimeOffset At => DateTimeOffset.UnixEpoch.AddDays(1);
    }

    private static (ConnectionDocumentRecordStore Store, Mock<IDocumentRecordConnection> Connection) Store()
    {
        var connection = new Mock<IDocumentRecordConnection>();
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<long>.Success(8));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Success(true));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IRecordRequirement>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IRecordRequirement>>.Success([]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IRequirementEvent>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IRequirementEvent>>.Success([]));
        return (new ConnectionDocumentRecordStore(connection.Object, Finance, Rayburn, [], NullLogger<ConnectionDocumentRecordStore>.Instance), connection);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task ASaveOfARequirementReachesTheConnectionAsItsCommandWithTheRevision()
    {
        var (store, connection) = Store();
        var requirement = new Requirement(Guid.CreateVersion7(), Guid.CreateVersion7(), "Open");

        var result = await store.Requirements.Save(Finance, requirement, 7, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        connection.Verify(
            c => c.Execute(It.Is<SaveRecordRequirementCommand>(command => ReferenceEquals(command.Requirement, requirement) && command.ExpectedRevision == 7 && command.OrganizationId == Finance), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task AMoveReachesTheConnectionAsOneCommandCarryingTheRequirementAndTheEvent()
    {
        var (store, connection) = Store();
        var requirement = new Requirement(Guid.CreateVersion7(), Guid.CreateVersion7(), "Met");
        var step = new Step(Guid.CreateVersion7(), requirement.Id);

        var result = await store.Requirements.Move(Finance, requirement, step, 7, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        connection.Verify(
            c => c.Execute(It.Is<MoveRequirementCommand>(command => ReferenceEquals(command.Requirement, requirement) && ReferenceEquals(command.Step, step)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task AnEventIsRecordedWithNoRevision()
    {
        var (store, connection) = Store();

        var result = await store.RequirementHistory.Record(Finance, new Step(Guid.CreateVersion7(), Guid.CreateVersion7()), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        connection.Verify(c => c.Execute(It.IsAny<RecordRequirementEventCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task TheOrganizationListSendsTheStatusesTheDueDateAndThePageTheCallerNamed()
    {
        var (store, connection) = Store();

        var result = await store.Requirements.InStatuses(Finance, ["Open", "Held"], new DateOnly(2026, 12, 31), 20, 10, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        connection.Verify(
            c => c.Execute(
                It.Is<ListOrganizationRequirementsCommand>(command =>
                    command.Statuses.SequenceEqual(new[] { "Open", "Held" }) && command.DueOnOrBefore == new DateOnly(2026, 12, 31) && command.Skip == 20 && command.Take == 10),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task TheRequirementAndEventListsReachTheConnectionAsTheirCommands()
    {
        var (store, connection) = Store();

        (await store.Requirements.List(Finance, Guid.CreateVersion7(), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await store.RequirementHistory.List(Finance, Guid.CreateVersion7(), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        connection.Verify(c => c.Execute(It.IsAny<ListRecordRequirementsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ListRequirementEventsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallForAnotherOrganizationIsRefusedAndNothingIsSent()
    {
        var (store, connection) = Store();

        var result = await store.Requirements.InStatuses(Legal, ["Open"], null, 0, 10, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
        connection.Verify(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IRecordRequirement>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task ARequirementWithNoStatusIsRefusedBeforeItIsSent()
    {
        var (store, connection) = Store();

        var result = await store.Requirements.Save(Finance, new Requirement(Guid.CreateVersion7(), Guid.CreateVersion7(), string.Empty), 7, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
        connection.Verify(c => c.Execute(It.IsAny<IDocumentRecordCommand<long>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
