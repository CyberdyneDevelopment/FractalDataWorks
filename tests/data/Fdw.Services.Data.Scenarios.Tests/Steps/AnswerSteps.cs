using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps that check the last answer: its status and the codes it carries.</summary>
[Binding]
internal sealed class AnswerSteps
{
    private readonly ScenarioState _state;

    public AnswerSteps(ScenarioState state) => _state = state;

    [Then("the answer status is {int}")]
    public void StatusIs(int status) => Last().Status.ShouldBe(status, Last().Body);

    [Then("the answer carries the code {word}")]
    public void CarriesCode(string code) => Last().Body.ShouldContain(code, Case.Sensitive, Last().Body);

    [Then("the answer carries the codes {word} and {word}")]
    public void CarriesCodes(string first, string second)
    {
        Last().Body.ShouldContain(first, Case.Sensitive, Last().Body);
        Last().Body.ShouldContain(second, Case.Sensitive, Last().Body);
    }

    [Then("the answer names row {int} with DATA-21676")]
    public void NamesRow(int position)
    {
        Last().Body.ShouldContain("DATA-21676", Case.Sensitive, Last().Body);
        Last().Body.ShouldContain($"Row {position} of the add is refused", Case.Sensitive, Last().Body);
    }

    // DATA-21676 follows a refusal whose own message does not say which row it is about (DataOptionRowsLog.RowRefused). A refusal that names its row
    // itself (DATA-21671, 21672, 21677: "Row {position} ...") is answered alone, so the answer names the row once and carries no DATA-21676 (FDW-9464).
    [Then("the answer's own reason names row {int}, so it carries no code DATA-21676")]
    public void OwnReasonNamesRow(int position)
    {
        Last().Body.ShouldContain($"Row {position} ", Case.Sensitive, Last().Body);
        Last().Body.ShouldNotContain("DATA-21676", Case.Sensitive, Last().Body);
    }

    private Answer Last() => _state.Answered;
}
