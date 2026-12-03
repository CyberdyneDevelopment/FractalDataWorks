using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Removes the pipeline a scenario made (FDW-8724), abstract or real.</summary>
[Binding]
internal sealed class AbstractPipelineHooks(ScenarioState state, AbstractPipelineState pipeline)
{
    [AfterScenario("@FDW-8724")]
    public async Task RemoveWhatTheScenarioMade()
    {
        if (pipeline.Name is { } name)
        {
            // A scenario whose creation was refused made nothing, so the delete may answer 404.
            var answer = await state.SendAsync(HttpMethod.Delete, $"/pipelines/{name}", null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
        }
    }
}
