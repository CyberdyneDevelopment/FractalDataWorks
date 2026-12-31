using System;
using System.Net.Http;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The steps of the record of a failed run (FDW-11119).</summary>
[Binding]
internal sealed class FailedRunRecordSteps(ScenarioState state)
{
    private const string PipelinesReader = "FDW_SCENARIO_TOKEN_PIPELINES_READ";

    [Then("a person who only reads pipelines is answered the run with the error number {int} and without {string}")]
    public async Task ThenTheReaderIsAnsweredTheRun(int errorNumber, string absent)
    {
        var answer = await state.ExpectAsync(
            HttpMethod.Get, $"/etl/executions/{state.Run.ShouldNotBeNull().ExecutionId}", null, [200], TestContext.Current.CancellationToken, PipelinesReader).ConfigureAwait(false);

        answer.Body.ShouldContain($"error {errorNumber}");
        answer.Body.ShouldNotContain(absent, Case.Insensitive);
    }
}
