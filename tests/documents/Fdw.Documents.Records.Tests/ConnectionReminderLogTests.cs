using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records.Tests;

/// <summary>
/// Tests for the reminder log of FDW's document record store (FDW-9033, FDW-9089): each new call reaches the organization's DocumentRecord
/// connection as its command, a call for another organization is refused, and an incomplete reminder is refused before it is sent.
/// </summary>
public sealed class ConnectionReminderLogTests
{
    private static readonly Guid Rayburn = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Legal = new("44444444-0000-0000-0000-000000000002");

    private sealed record Entry(Guid Id, string Channel, IReadOnlyList<string> Recipients) : IReminderEntry
    {
        public Guid? RuleId { get; } = Guid.CreateVersion7();
        public string RuleName => "Executed to Recorded";
        public Guid? DocumentId { get; } = Guid.CreateVersion7();
        public Guid? RequirementId => null;
        public string Level => "Escalation";
        public DateTimeOffset SentAt => DateTimeOffset.UnixEpoch.AddDays(1);
        public bool Delivered => true;
        public string? Note => null;
    }

    private static (ConnectionDocumentRecordStore Store, Mock<IDocumentRecordConnection> Connection) Store()
    {
        var connection = new Mock<IDocumentRecordConnection>();
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Success(true));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IReminderEntry>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IReminderEntry>>.Success([]));
        return (new ConnectionDocumentRecordStore(connection.Object, Finance, Rayburn, [], NullLogger<ConnectionDocumentRecordStore>.Instance), connection);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task AnEntryIsRecordedAsItsCommandCarryingEveryRecipient()
    {
        var (store, connection) = Store();
        var entry = new Entry(Guid.CreateVersion7(), "Teams", ["pat@example.test", "sam@example.test"]);

        var result = await store.Reminders.Record(Finance, entry, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        connection.Verify(
            c => c.Execute(It.Is<RecordReminderCommand>(command => ReferenceEquals(command.Entry, entry) && command.OrganizationId == Finance), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Records")]
    public async Task TheListsReachTheConnectionAsTheirCommands()
    {
        var (store, connection) = Store();

        (await store.Reminders.ListForDocument(Finance, Guid.CreateVersion7(), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await store.Reminders.List(Finance, Guid.CreateVersion7(), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await store.Reminders.ListLatest(Finance, 5, 25, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        connection.Verify(c => c.Execute(It.IsAny<ListDocumentRemindersCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.IsAny<ListReminderEntriesCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.Verify(c => c.Execute(It.Is<ListLatestRemindersCommand>(command => command.Skip == 5 && command.Take == 25), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallForAnotherOrganizationIsRefusedAndNothingIsSent()
    {
        var (store, connection) = Store();

        var result = await store.Reminders.ListLatest(Legal, 0, 25, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
        connection.Verify(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<IReminderEntry>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task AnEntryWithNoRecipientIsRefusedBeforeItIsSent()
    {
        var (store, connection) = Store();

        var result = await store.Reminders.Record(Finance, new Entry(Guid.CreateVersion7(), "Email", []), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
        connection.Verify(c => c.Execute(It.IsAny<IDocumentRecordCommand<bool>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
