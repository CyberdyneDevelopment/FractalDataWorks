using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Revokes the grant a scenario made, then removes its data store (FDW-10801).</summary>
[Binding]
internal sealed class PurposedConnectionHooks
{
    private readonly ScenarioState _state;
    private readonly PurposedConnectionState _purposed;

    public PurposedConnectionHooks(ScenarioState state, PurposedConnectionState purposed)
    {
        _state = state;
        _purposed = purposed;
    }

    [AfterScenario("@FDW-10801")]
    public async Task RemoveWhatTheScenarioMade()
    {
        var failures = new List<Exception>();
        if (_purposed.Granted is { } granted)
            await Remove(failures, () => PurposedConnectionCalls.Revoke(_state, granted.Tenant, granted.Connection, CancellationToken.None)).ConfigureAwait(false);
        if (_purposed.Store is { } store)
            await Remove(failures, () => PurposedConnectionCalls.Remove(_state, store, CancellationToken.None)).ConfigureAwait(false);
        if (failures.Count > 0)
            throw new AggregateException("The scenario could not remove everything it made.", failures);
    }

    private static async Task Remove(List<Exception> failures, Func<Task<Answer>> remove)
    {
        try
        {
            var answer = await remove().ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }
}
