using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Removes what a promotion scenario made: a data view and a calculation first, then the data set, then the data store it read, then the workspaces, the third one too (the one the writer joins in the owning-workspace scenarios).</summary>
[Binding]
internal sealed class PromotionHooks
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly PromotionState _promotion;

    public PromotionHooks(ScenarioState state, PromotionState promotion)
    {
        _state = state;
        _promotion = promotion;
    }

    [AfterScenario]
    public async Task RemoveWhatThePromotionMade()
    {
        // A data view shows the data set, the data set reads the store and a workspace holds them all, so they go in that order; each goes even when the one before it
        // failed to. A calculation is removed by its id.
        var failures = new System.Collections.Generic.List<Exception>();
        await Remove(failures, _promotion.View?.Name, "data-views").ConfigureAwait(false);
        foreach (var view in _promotion.Views)
            await Remove(failures, view.Name, "data-views").ConfigureAwait(false);
        foreach (var left in _promotion.ToDelete)
            await Remove(failures, left.Name, "datasets").ConfigureAwait(false);
        await Remove(failures, _promotion.Calculation?.Id.ToString("D"), "calculation-entities").ConfigureAwait(false);
        await Remove(failures, _promotion.DataSet?.Name, "datasets").ConfigureAwait(false);
        await Remove(failures, _promotion.Store?.Name, "datastores").ConfigureAwait(false);
        await Remove(failures, _promotion.Source?.Name, "workspaces").ConfigureAwait(false);
        await Remove(failures, _promotion.Target?.Name, "workspaces").ConfigureAwait(false);
        await Remove(failures, _promotion.Foreign?.Name, "workspaces").ConfigureAwait(false);
        if (failures.Count > 0)
            throw new AggregateException("The promotion scenario could not remove everything it made.", failures);
    }

    private async Task Remove(System.Collections.Generic.List<Exception> failures, string? name, string route)
    {
        if (name is null)
            return;

        try
        {
            var answer = await _state.SendAsAsync(Permission.Promote, HttpMethod.Delete, $"{Routes}/{route}/{name}", null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204], answer.Body);
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }
}
