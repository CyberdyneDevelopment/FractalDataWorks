using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Removes the template and the pipelines the cost scenario added (FDW-8840), on the ETL host they were made on.</summary>
[Binding]
internal sealed class TemplateListCostHooks(ScenarioState state, TemplateListCostState cost)
{
    [AfterScenario("@FDW-8840")]
    public async Task RemoveWhatTheScenarioMade()
    {
        if (cost.Template is { } template)
        {
            await Remove(template).ConfigureAwait(false);
        }

        foreach (var name in cost.Filler)
        {
            await Remove(name).ConfigureAwait(false);
        }
    }

    private async Task Remove(string name)
    {
        var removed = await state.SendAsync(HttpMethod.Delete, $"/pipelines/{name}", null, CancellationToken.None, addressVariable: ScenarioHost.EtlAddressVariable).ConfigureAwait(false);
        removed.Status.ShouldBeOneOf([200, 204, 404], removed.Body);
    }
}
