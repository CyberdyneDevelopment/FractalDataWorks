using Fdw.Schema;

namespace Fdw.Commands.Data.Abstractions.Tests.Commands;

/// <summary>
/// FDW-8698: an update never writes a field its read did not return. The container is the one Mike described: an execution item whose TenantId is typed
/// Metadata and whose ResultMessage is typed Descriptive, so a plain read leaves both at their defaults on the record it returns.
/// </summary>
public sealed class UpdateScopeTests
{
    private static IField Field(string name, IDatumType role)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.Role).Returns(role);
        return field.Object;
    }

    // The fields an update may set; the key (Id) is not among them.
    private static readonly IField[] Updatable =
    [
        Field("State", DatumTypes.NotYetTyped),
        Field("TenantId", DatumTypes.ByName("Metadata")),
        Field("ResultMessage", DatumTypes.ByName("Descriptive")),
    ];

    private static readonly IField[] All = [Field("Id", DatumTypes.ByName("Identifier")), .. Updatable];

    // What a plain read returns: TenantId and ResultMessage were withheld, so they hold their defaults.
    private sealed class ExecutionItemRead
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string State { get; set; } = "Running";
        public Guid TenantId { get; set; }
        public string? ResultMessage { get; set; }
    }

    [UpdateRecord]
    private sealed class StateChange
    {
        public string State { get; set; } = "Running";
    }

    private sealed class StateOnly
    {
        public string State { get; set; } = "Running";
    }

    private static IDataCommand Stating(params string[] sets)
    {
        var command = new Mock<IStatedFieldsCommand>();
        command.Setup(c => c.Sets).Returns(sets);
        return command.Object;
    }

    private static IDataCommand Unstated() => new Mock<IDataCommand>().Object;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStateChangeOfARecordReadWithTenantIdTypedMetadataIsRefusedWhenItStatesNoFieldsSoTheTenantIsNeverBlanked()
    {
        var choice = UpdateScope.Of(Unstated(), new ExecutionItemRead(), All, Updatable);

        choice.Problem.ShouldNotBeNull();
        choice.Problem.ShouldContain("TenantId");
        choice.Problem.ShouldContain("ResultMessage");
        choice.Fields.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AStateChangeThatStatesItsFieldsWritesOnlyThoseAndLeavesTenantIdAndResultMessageAlone()
    {
        var choice = UpdateScope.Of(Stating("State"), new ExecutionItemRead(), All, Updatable);

        choice.Problem.ShouldBeNull();
        choice.Fields.Select(f => f.Name).ShouldBe(["State"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ARecordBuiltOnlyToUpdateWritesTheFieldsItCarries()
    {
        var choice = UpdateScope.Of(Unstated(), new StateChange(), All, Updatable);

        choice.Problem.ShouldBeNull();
        choice.Fields.ShouldBe(Updatable);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ARecordThatCarriesNoWithheldFieldIsWrittenAsBefore()
    {
        var choice = UpdateScope.Of(Unstated(), new StateOnly(), All, Updatable);

        choice.Problem.ShouldBeNull();
        choice.Fields.ShouldBe(Updatable);
    }

    [Theory]
    [InlineData("Colour", "not a field of the container")]
    [InlineData("TenantId", "does not carry it")]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedFieldTheContainerLacksOrTheRecordDoesNotCarryIsRefused(string stated, string reason)
    {
        var choice = UpdateScope.Of(Stating(stated), new StateOnly(), All, Updatable);

        choice.Problem.ShouldNotBeNull().ShouldContain(reason);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AnUpdateThatStatesNoFieldAtAllIsRefused()
        => UpdateScope.Of(Stating(), new StateOnly(), All, Updatable).Problem.ShouldNotBeNull().ShouldContain("no field");

    // A stated key is written by the store, never by an update: it is not set, as before, and the update is not refused for stating it.
    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "DataIntegrity")]
    public void AStatedFieldTheStoreWritesItselfIsNotWritten()
    {
        var choice = UpdateScope.Of(Stating("Id", "State"), new ExecutionItemRead(), All, Updatable);

        choice.Problem.ShouldBeNull();
        choice.Fields.Select(f => f.Name).ShouldBe(["State"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ASelectionWhoseNullHandlingIsNoneThePlatformHasIsRefusedNotWrittenWithAChoiceNobodyMade()
    {
        var choice = UpdateScope.Chosen(UpdateFieldSelection.OfAll(UpdateNullHandlings.ByName("NoSuchHandling")), new StateOnly(), All, Updatable);

        choice.Problem.ShouldNotBeNull().ShouldContain("null handling");
        choice.Fields.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AConnectionThatWritesWholeRecordsRefusesAnUpdateThatStatesFieldsAndTakesOneThatStatesNone()
    {
        UpdateScope.WholeRecordProblem(Stating("State")).ShouldNotBeNull();
        UpdateScope.WholeRecordProblem(Unstated()).ShouldBeNull();
    }
}
