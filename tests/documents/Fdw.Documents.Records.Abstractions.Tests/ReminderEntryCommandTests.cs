using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;

namespace Fdw.Documents.Records.Abstractions.Tests;

/// <summary>
/// Tests for the reminder commands (FDW-9033, FDW-9089): each says what is wrong with itself before it is sent, and says nothing when it is whole.
/// </summary>
public sealed class ReminderEntryCommandTests
{
    private static readonly Guid Organization = Guid.CreateVersion7();

    private sealed record Entry(
        Guid Id,
        Guid? RuleId,
        string RuleName,
        Guid? DocumentId,
        Guid? RequirementId,
        string Level,
        string Channel,
        IReadOnlyList<string> Recipients,
        DateTimeOffset SentAt) : IReminderEntry
    {
        public bool Delivered => false;
        public string? Note => "mailbox full";
    }

    private static Entry Whole() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Executed to Recorded", Guid.CreateVersion7(), null, "First", "Email", ["pat@example.test", "sam@example.test"], DateTimeOffset.UnixEpoch.AddDays(1));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AWholeEntryAboutADocumentHasNoProblem() =>
        new RecordReminderCommand(Organization, Whole()).FirstProblem().ShouldBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AWholeEntryAboutARequirementOnlyHasNoProblem() =>
        new RecordReminderCommand(Organization, Whole() with { DocumentId = null, RequirementId = Guid.CreateVersion7() }).FirstProblem().ShouldBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AnEntryAboutNeitherADocumentNorARequirementIsRefused() =>
        new RecordReminderCommand(Organization, Whole() with { DocumentId = null, RequirementId = null }).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AnEntryWhoseRuleOrSubjectIdIsNotAUuidV7IsRefused()
    {
        new RecordReminderCommand(Organization, Whole() with { RuleId = Guid.NewGuid() }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { DocumentId = Guid.NewGuid() }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { RequirementId = Guid.NewGuid() }).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AnEntryWithNoRuleNameLevelChannelOrTimeIsRefusedAndNoneIsMadeUp()
    {
        new RecordReminderCommand(Organization, Whole() with { RuleName = " " }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { Level = string.Empty }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { Channel = string.Empty }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { SentAt = default }).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AnEntryWithNoRecipientOrABlankOneIsRefused()
    {
        new RecordReminderCommand(Organization, Whole() with { Recipients = [] }).FirstProblem().ShouldNotBeNull();
        new RecordReminderCommand(Organization, Whole() with { Recipients = ["pat@example.test", " "] }).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ARecordOfNoEntryIsRefused() =>
        new RecordReminderCommand(Organization, null).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheListsRefuseAnUnnamedOrganizationAnIdThatIsNotAUuidV7AndAPageThatIsNotOne()
    {
        new ListDocumentRemindersCommand(Guid.Empty, Guid.CreateVersion7()).FirstProblem().ShouldNotBeNull();
        new ListDocumentRemindersCommand(Organization, Guid.NewGuid()).FirstProblem().ShouldNotBeNull();
        new ListDocumentRemindersCommand(Organization, Guid.CreateVersion7()).FirstProblem().ShouldBeNull();
        new ListReminderEntriesCommand(Organization, Guid.NewGuid()).FirstProblem().ShouldNotBeNull();
        new ListReminderEntriesCommand(Organization, Guid.CreateVersion7()).FirstProblem().ShouldBeNull();
        new ListLatestRemindersCommand(Organization, 0, 25).FirstProblem().ShouldBeNull();
        new ListLatestRemindersCommand(Organization, -1, 25).FirstProblem().ShouldNotBeNull();
        new ListLatestRemindersCommand(Organization, 0, 0).FirstProblem().ShouldNotBeNull();
    }
}
