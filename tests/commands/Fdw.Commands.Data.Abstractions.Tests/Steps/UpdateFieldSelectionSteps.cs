using Fdw.Schema;
using Reqnroll;

namespace Fdw.Commands.Data.Abstractions.Tests.Steps;

/// <summary>The steps of UpdateFieldSelection.feature (FDW-8719): what UpdateScope decides for each way an update can state its fields.</summary>
[Binding]
internal sealed class UpdateFieldSelectionSteps
{
    private static readonly Dictionary<string, string> NullHandlingOf = new Dictionary<string, string>
    {
        ["writes"] = "Write",
        ["skips"] = "Skip",
    };

    private readonly UpdateFieldScenario _scenario;

    public UpdateFieldSelectionSteps(UpdateFieldScenario scenario) => _scenario = scenario;

    private static IField Field(string name, string datumType)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.Role).Returns(DatumTypes.ByName(datumType));
        return field.Object;
    }

    private static string[] Listed(string names) => names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static UpdateNullHandlingBase Handling(string verb) => UpdateNullHandlings.ByName(NullHandlingOf[verb]);

    private static IDataCommand Stating(IReadOnlyList<string>? sets, UpdateFieldSelection? selection)
    {
        var command = new Mock<IStatedFieldsCommand>();
        command.Setup(c => c.Sets).Returns(sets);
        command.Setup(c => c.Selection).Returns(selection);
        return command.Object;
    }

    private void Decide(IReadOnlyList<string>? sets, UpdateFieldSelection? selection)
    {
        _scenario.Command = Stating(sets, selection);
        _scenario.Choice = UpdateScope.Of(_scenario.Command, _scenario.Record, _scenario.Fields, _scenario.Fields);
    }

    [Given("a container whose updatable fields are:")]
    public void AContainerWhoseUpdatableFieldsAre(Table table)
        => _scenario.Fields = [.. table.Rows.Select(row => Field(row["field"], row["datum type"]))];

    [Given("a record read from it that carries every field, with these values:")]
    public void ARecordThatCarriesEveryField(Table table)
    {
        foreach (var row in table.Rows)
            _scenario.Record[row["field"]] = string.Equals(row["value"], "null", StringComparison.Ordinal) ? null : row["value"];
    }

    [When("an update selects the datum types {string} and {word} a null value")]
    public void SelectsDatumTypes(string types, string verb)
        => Decide(null, UpdateFieldSelection.OfDatumTypes(Handling(verb), Listed(types)));

    [When("an update selects the columns {string} and the datum types {string} and {word} a null value")]
    public void SelectsColumnsAndDatumTypes(string columns, string types, string verb)
        => Decide(null, new UpdateFieldSelection(Handling(verb), Listed(columns), Listed(types)));

    [When("an update selects the columns {string} and {word} a null value")]
    public void SelectsColumns(string columns, string verb)
        => Decide(null, UpdateFieldSelection.OfColumns(Handling(verb), Listed(columns)));

    [When("an update selects all fields and {word} a null value")]
    public void SelectsAll(string verb)
        => Decide(null, UpdateFieldSelection.OfAll(Handling(verb)));

    [When("an update states no fields")]
    public void StatesNoFields() => Decide(null, null);

    [When("an update states the columns {string} the shipped way")]
    public void StatesColumns(string columns) => Decide(Listed(columns), null);

    [When("an update states the columns {string} the shipped way and also selects all fields and {word} a null value")]
    public void StatesColumnsAndSelectsAll(string columns, string verb)
        => Decide(Listed(columns), UpdateFieldSelection.OfAll(Handling(verb)));

    [Then("it writes the fields {string}")]
    public void ItWritesTheFields(string fields)
    {
        _scenario.Choice.Problem.ShouldBeNull();
        _scenario.Choice.Fields.Select(field => field.Name).ShouldBe(Listed(fields));
    }

    [Then("it is not refused")]
    public void ItIsNotRefused() => _scenario.Choice.Problem.ShouldBeNull();

    [Then("it is refused saying {string}")]
    public void ItIsRefusedSaying(string text) => _scenario.Choice.Problem.ShouldNotBeNull().ShouldContain(text);

    [Then("a connection that writes whole records refuses it")]
    public void AWholeRecordConnectionRefusesIt() => UpdateScope.WholeRecordProblem(_scenario.Command).ShouldNotBeNull();
}
