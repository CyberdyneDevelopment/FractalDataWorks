using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps of the abstract data store scenarios (FDW-8723).</summary>
[Binding]
internal sealed class AbstractDataStoreSteps
{
    private readonly ScenarioState _state;
    private readonly AbstractDataStoreState _store;

    public AbstractDataStoreSteps(ScenarioState state, AbstractDataStoreState store)
    {
        _state = state;
        _store = store;
    }

    [When("the person makes an abstract data store with a {word} container")]
    public async Task MakeAbstract(string containerType)
    {
        _store.Name = AbstractDataStoreCalls.NewName();
        _state.Last = await AbstractDataStoreCalls.Create(_state, AbstractDataStoreCalls.Body(_store.Name, containerType, null), CancellationToken.None).ConfigureAwait(false);
    }

    [Given("an abstract data store with a {word} container")]
    public async Task AbstractMade(string containerType)
    {
        await MakeAbstract(containerType).ConfigureAwait(false);
        _state.Answered.Status.ShouldBe(201, _state.Answered.Body);
        using var made = _state.Answered.Json();
        _store.Id = made.RootElement.GetProperty("id").GetString();
    }

    [When("the person makes an abstract data store that states the scenario connection")]
    public async Task MakeAbstractWithConnection()
    {
        var connection = await AbstractDataStoreCalls.ScenarioConnection(_state, CancellationToken.None).ConfigureAwait(false);
        _store.Name = AbstractDataStoreCalls.NewName();
        _state.Last = await AbstractDataStoreCalls.Create(_state, AbstractDataStoreCalls.Body(_store.Name, "Table", connection), CancellationToken.None).ConfigureAwait(false);
    }

    [When("the person discovers the data store")]
    public async Task Discover() =>
        _state.Last = await AbstractDataStoreCalls.Discover(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);

    [When("the person connects the data store to the scenario connection")]
    public async Task Connect()
    {
        var connection = await AbstractDataStoreCalls.ScenarioConnection(_state, CancellationToken.None).ConfigureAwait(false);
        _state.Last = await AbstractDataStoreCalls.Connect(_state, _store.Made, connection, CancellationToken.None).ConfigureAwait(false);
    }

    [Given("the data store has been connected to the scenario connection")]
    public async Task Connected()
    {
        await Connect().ConfigureAwait(false);
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
    }

    [When("the person deletes the data store")]
    public async Task Delete() =>
        _state.Last = await AbstractDataStoreCalls.Delete(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);

    [When("the person saves the data store with the path {word} in place of its planned path")]
    public async Task SaveOtherPath(string pathName) =>
        _state.Last = await AbstractDataStoreCalls.SavePaths(_state, _store.Made, [pathName], CancellationToken.None).ConfigureAwait(false);

    [When("the person saves the data store keeping its planned path")]
    public async Task SaveSamePath() =>
        _state.Last = await AbstractDataStoreCalls.SavePaths(_state, _store.Made, [AbstractDataStoreCalls.PlannedPath], CancellationToken.None).ConfigureAwait(false);

    [Then("the answer is a removal")]
    public void IsRemoval() => _state.Answered.Status.ShouldBeOneOf([200, 204], _state.Answered.Body);

    [Then("the answer does not carry the code {word}")]
    public void DoesNotCarryCode(string code) => _state.Answered.Body.ShouldNotContain(code, Case.Sensitive, _state.Answered.Body);

    [Then("the data store is no longer there")]
    public async Task IsGone()
    {
        var answer = await _state.SendAsAsync(
            Permission.Write, System.Net.Http.HttpMethod.Post, "/api/v1/datastores/get", JsonSerializer.Serialize(new { name = _store.Made }), CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(404, answer.Body);
    }

    [Then("the data store holds the path {word} and not its planned path")]
    public async Task HoldsOnly(string pathName)
    {
        using var store = await AbstractDataStoreCalls.Read(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);
        AbstractDataStoreCalls.HoldsPathNamed(store, pathName).ShouldBeTrue(store.RootElement.GetRawText());
        AbstractDataStoreCalls.HoldsPath(store).ShouldBeFalse(store.RootElement.GetRawText());
    }

    [Then("the data store is abstract and shows no connection")]
    public async Task IsAbstract()
    {
        using var store = await AbstractDataStoreCalls.Read(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);
        store.RootElement.GetProperty("isAbstract").GetBoolean().ShouldBeTrue(store.RootElement.GetRawText());
        store.RootElement.GetProperty("storeType").GetString().ShouldBe("Abstract", store.RootElement.GetRawText());
        store.RootElement.TryGetProperty("connectionId", out _).ShouldBeFalse(store.RootElement.GetRawText());
        store.RootElement.TryGetProperty("connectionName", out _).ShouldBeFalse(store.RootElement.GetRawText());
    }

    [Then("the data store is still abstract")]
    public Task StillAbstract() => IsAbstract();

    [Then("the data store holds its planned path")]
    public async Task HoldsPath()
    {
        using var store = await AbstractDataStoreCalls.Read(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);
        AbstractDataStoreCalls.HoldsPath(store).ShouldBeTrue(store.RootElement.GetRawText());
    }

    [Then("the data store keeps its id and is real on the scenario connection")]
    public async Task RealInPlace()
    {
        var connection = await AbstractDataStoreCalls.ScenarioConnection(_state, CancellationToken.None).ConfigureAwait(false);
        using var store = await AbstractDataStoreCalls.Read(_state, _store.Made, CancellationToken.None).ConfigureAwait(false);
        var root = store.RootElement;
        root.GetProperty("id").GetString().ShouldBe(_store.Id, root.GetRawText());
        root.GetProperty("isAbstract").GetBoolean().ShouldBeFalse(root.GetRawText());
        root.GetProperty("storeType").GetString().ShouldNotBe("Abstract", root.GetRawText());
        root.GetProperty("connectionName").GetString().ShouldBe(connection, root.GetRawText());
        root.GetProperty("connectionId").ValueKind.ShouldBe(JsonValueKind.String, root.GetRawText());
    }
}
