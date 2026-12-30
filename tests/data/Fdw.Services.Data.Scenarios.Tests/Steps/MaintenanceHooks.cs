using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Removes what a maintenance scenario made: the schedule, then its pipeline.</summary>
[Binding]
internal sealed class MaintenanceHooks
{
    private readonly ScenarioState _state;
    private readonly MaintenanceState _maintenance;

    public MaintenanceHooks(ScenarioState state, MaintenanceState maintenance)
    {
        _state = state;
        _maintenance = maintenance;
    }

    [AfterScenario]
    public async Task RemoveWhatTheMaintenanceMade()
    {
        var failures = new List<Exception>();
        if (_maintenance.ScheduleMade)
            await Remove(failures, $"/schedules/{_maintenance.Schedule}").ConfigureAwait(false);
        if (_maintenance.PipelineMade)
            await Remove(failures, $"/pipelines/{_maintenance.Pipeline}").ConfigureAwait(false);
        if (failures.Count > 0)
            throw new AggregateException("The maintenance scenario could not remove everything it made.", failures);
    }

    private async Task Remove(List<Exception> failures, string route)
    {
        try
        {
            var answer = await MaintenanceCalls.Send(_state, _maintenance.Person, HttpMethod.Delete, route, null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204], answer.Body);
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }
}
