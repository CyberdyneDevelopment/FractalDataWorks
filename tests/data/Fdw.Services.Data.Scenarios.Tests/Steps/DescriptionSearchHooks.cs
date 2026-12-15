using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a description search scenario, removes the data sets it made and puts the search reach back.</summary>
[Binding]
internal sealed class DescriptionSearchHooks
{
    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;

    public DescriptionSearchHooks(ScenarioState state, DescriptionSearchState search)
    {
        _state = state;
        _search = search;
    }

    [AfterScenario]
    public async Task PutBackWhatTheScenarioChanged()
    {
        try
        {
            foreach (var made in _search.DataSets.Values.Where(made => !made.Fixture))
                await DataSetKindCalls.Remove(_state, made.Name, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            if (_search is { ReachSet: true, ReachBefore: { } found })
                await DescriptionSearchCalls.PutBackReach(_state, found, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
