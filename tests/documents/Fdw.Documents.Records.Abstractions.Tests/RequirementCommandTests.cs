using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;

namespace Fdw.Documents.Records.Abstractions.Tests;

/// <summary>
/// Tests for the requirement commands (FDW-9032): each says what is wrong with itself before it is sent, and says nothing when it is whole.
/// </summary>
public sealed class RequirementCommandTests
{
    private static readonly Guid Organization = Guid.CreateVersion7();

    private sealed record Requirement(Guid Id, Guid? RuleId, string Status) : IRecordRequirement
    {
        public Guid RecordId { get; } = Guid.CreateVersion7();
        public string ExpectedDocumentType => "Lease";
        public Guid? SatisfiedBy => null;
        public DateTimeOffset? DueDate => null;
    }

    private sealed record Step(Guid Id, Guid RequirementId, string Outcome, string By, DateTimeOffset At) : IRequirementEvent
    {
        public Guid? ByUserId => null;

        public string? Comment => null;
    }

    private static Requirement WholeRequirement() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Open");

    private static Step WholeStep(Guid requirementId) =>
        new(Guid.CreateVersion7(), requirementId, "Approved", "Pat", DateTimeOffset.UnixEpoch.AddDays(1));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AWholeSaveOfARequirementHasNoProblem() =>
        new SaveRecordRequirementCommand(Organization, WholeRequirement(), 3).FirstProblem().ShouldBeNull();

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    [InlineData("")]
    [InlineData("  ")]
    public void ARequirementWithNoStatusIsRefusedAndNoStatusIsMadeUp(string status) =>
        new SaveRecordRequirementCommand(Organization, WholeRequirement() with { Status = status }, 3).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ARequirementSetByHandHasNoRuleAndNoProblem() =>
        new SaveRecordRequirementCommand(Organization, WholeRequirement() with { RuleId = null }, 3).FirstProblem().ShouldBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ARequirementWhoseRuleIdIsNotAUuidV7IsRefused() =>
        new SaveRecordRequirementCommand(Organization, WholeRequirement() with { RuleId = Guid.NewGuid() }, 3).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ASaveOfNoRequirementIsRefused() =>
        new SaveRecordRequirementCommand(Organization, null, 3).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AWholeStepHasNoProblem() =>
        new RecordRequirementEventCommand(Organization, WholeStep(Guid.CreateVersion7())).FirstProblem().ShouldBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AStepWithNoOutcomeNoUserOrNoTimeIsRefused()
    {
        var requirementId = Guid.CreateVersion7();
        var whole = WholeStep(requirementId);

        new RecordRequirementEventCommand(Organization, whole with { Outcome = " " }).FirstProblem().ShouldNotBeNull();
        new RecordRequirementEventCommand(Organization, whole with { By = string.Empty }).FirstProblem().ShouldNotBeNull();
        new RecordRequirementEventCommand(Organization, whole with { At = default }).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AMoveHasNoProblemWhenTheStepIsAboutTheRequirementSaved()
    {
        var requirement = WholeRequirement();

        new MoveRequirementCommand(Organization, requirement, WholeStep(requirement.Id), 3).FirstProblem().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AMoveWhoseStepIsAboutAnotherRequirementIsRefused() =>
        new MoveRequirementCommand(Organization, WholeRequirement(), WholeStep(Guid.CreateVersion7()), 3).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AMoveWithNoStepIsRefused() =>
        new MoveRequirementCommand(Organization, WholeRequirement(), null, 3).FirstProblem().ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheListsRefuseAnUnnamedOrganizationOrAnIdThatIsNotAUuidV7()
    {
        new ListRecordRequirementsCommand(Guid.Empty, Guid.CreateVersion7()).FirstProblem().ShouldNotBeNull();
        new ListRecordRequirementsCommand(Organization, Guid.NewGuid()).FirstProblem().ShouldNotBeNull();
        new ListRequirementEventsCommand(Organization, Guid.NewGuid()).FirstProblem().ShouldNotBeNull();
        new ListRequirementEventsCommand(Organization, Guid.CreateVersion7()).FirstProblem().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheOrganizationListHasNoProblemWhenItNamesStatusesAndAPage() =>
        new ListOrganizationRequirementsCommand(Organization, ["Open", "Waiting"], new DateOnly(2026, 12, 31), 0, 50).FirstProblem().ShouldBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheOrganizationListRefusesNoStatusABlankStatusAndAPageThatIsNotOne()
    {
        new ListOrganizationRequirementsCommand(Organization, [], null, 0, 50).FirstProblem().ShouldNotBeNull();
        new ListOrganizationRequirementsCommand(Organization, ["Open", " "], null, 0, 50).FirstProblem().ShouldNotBeNull();
        new ListOrganizationRequirementsCommand(Organization, ["Open"], null, -1, 50).FirstProblem().ShouldNotBeNull();
        new ListOrganizationRequirementsCommand(Organization, ["Open"], null, 0, 0).FirstProblem().ShouldNotBeNull();
    }
}
