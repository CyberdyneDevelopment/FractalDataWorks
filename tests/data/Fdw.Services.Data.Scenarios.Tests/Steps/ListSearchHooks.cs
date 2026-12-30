using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a description search scenario of the data store, container and data view lists, removes what it made.</summary>
[Binding]
internal sealed class ListSearchHooks
{
    private readonly ScenarioState _state;
    private readonly ListSearchState _lists;

    public ListSearchHooks(ScenarioState state, ListSearchState lists)
    {
        _state = state;
        _lists = lists;
    }

    [AfterScenario]
    public async Task RemoveWhatTheScenarioMade()
    {
        // A view goes before the view it is made from, and before the data set it shows; the data stores go even when removing something else failed.
        try
        {
            foreach (var view in Enumerable.Reverse(_lists.Views))
                await ListSearchCalls.Remove(_state, $"data-views/{view}", CancellationToken.None).ConfigureAwait(false);
            foreach (var dataSet in _lists.DataSets)
                await ListSearchCalls.Remove(_state, $"datasets/{dataSet}", CancellationToken.None).ConfigureAwait(false);
            if (_lists.Tag is { } tag)
                await ListSearchCalls.Remove(_state, $"tags/{tag}", CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            foreach (var store in _lists.Stores)
                await ListSearchCalls.Remove(_state, $"datastores/{store}", CancellationToken.None).ConfigureAwait(false);
        }
    }
}
