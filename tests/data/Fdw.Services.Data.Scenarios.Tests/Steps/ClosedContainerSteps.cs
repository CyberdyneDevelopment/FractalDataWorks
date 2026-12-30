using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of ClosedContainers.feature. The data set kind scenarios' hook removes the data set.</summary>
[Binding]
internal sealed class ClosedContainerSteps
{
    private readonly ScenarioState _state;
    private readonly DataSetKindState _kinds;

    public ClosedContainerSteps(ScenarioState state, DataSetKindState kinds)
    {
        _state = state;
        _kinds = kinds;
    }

    [Given("a data set of one source over the closed container")]
    public Task OneSource() => Make(name => new
    {
        name,
        version = "1.0",
        fields = new[] { DataSetKindBodies.OrdersFieldBody() },
        keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
        sources = new[] { DataSetKindBodies.Closed(1) },
    });

    [Given("a data set that stacks the orders container and the closed container")]
    public Task Stacked() => Make(name => new
    {
        name,
        version = "1.0",
        fields = new[] { DataSetKindBodies.OrdersFieldBody() },
        keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
        sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Closed(2) },
        sourceCombination = "Union",
    });

    [When("the person previews the data set")]
    public async Task Previews() => _state.Last = await _state.SendAsync(
        HttpMethod.Post,
        "/api/v1/schema/preview",
        JsonSerializer.Serialize(new
        {
            dataSetName = _kinds.Name ?? throw new InvalidOperationException("The scenario previews a data set before it created one."),
            maxRows = 10,
        }),
        CancellationToken.None).ConfigureAwait(false);

    private async Task Make(Func<string, object> body)
    {
        var name = $"ScenarioClosed{Guid.NewGuid():N}"[..28];
        var answer = await DataSetKindCalls.Create(_state, body(name), CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        _kinds.Name = name;
    }
}
