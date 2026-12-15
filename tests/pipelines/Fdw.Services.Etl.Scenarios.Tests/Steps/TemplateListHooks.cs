using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Removes the templates and the tag a templates list scenario made (FDW-8857, FDW-8831), on the ETL host they were made on.</summary>
[Binding]
internal sealed class TemplateListHooks(ScenarioState state, TemplateListState templates)
{
    [AfterScenario("@FDW-8857")]
    public async Task RemoveWhatTheScenarioMade()
    {
        foreach (var name in templates.Templates.Values)
        {
            // A scenario whose creation was refused made nothing, so the delete may answer 404.
            var removed = await state.SendAsync(HttpMethod.Delete, $"/pipelines/{name}", null, CancellationToken.None, addressVariable: ScenarioHost.EtlAddressVariable).ConfigureAwait(false);
            removed.Status.ShouldBeOneOf([200, 204, 404], removed.Body);
        }

        if (templates.Tag is { } tag)
        {
            var removed = await state.SendAsync(HttpMethod.Delete, $"/tags/{tag}", null, CancellationToken.None, addressVariable: ScenarioHost.EtlAddressVariable).ConfigureAwait(false);
            removed.Status.ShouldBeOneOf([200, 204, 404], removed.Body);
        }
    }
}
