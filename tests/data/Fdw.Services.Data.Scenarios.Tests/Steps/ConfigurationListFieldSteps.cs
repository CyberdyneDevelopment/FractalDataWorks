using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps that give a workspace a display name or a purpose and a connection an environment, and read a connection's environment back (FDW-8168). The
/// searches and the answers are the description search's steps.
/// </summary>
[Binding]
internal sealed class ConfigurationListFieldSteps
{
    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _words;
    private readonly ConfigurationListState _lists;

    public ConfigurationListFieldSteps(ScenarioState state, DescriptionSearchState words, ConfigurationListState lists)
    {
        _state = state;
        _words = words;
        _lists = lists;
    }

    [Given("the workspace {string} with the display name {string}")]
    public Task WithDisplayName(string alias, string displayName)
        => Make("workspace", alias, new Dictionary<string, string>(StringComparer.Ordinal) { ["displayName"] = _words.Expand(displayName) });

    [Given("the workspace {string} with the purpose {string}")]
    public Task WithPurpose(string alias, string purpose)
        => Make("workspace", alias, new Dictionary<string, string>(StringComparer.Ordinal) { ["purpose"] = _words.Expand(purpose) });

    [Given("the workspace {string} with the display name {string} and the purpose {string}")]
    public Task WithBoth(string alias, string displayName, string purpose)
        => Make("workspace", alias, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["displayName"] = _words.Expand(displayName),
            ["purpose"] = _words.Expand(purpose),
        });

    [Given("the connection {string} in the environment {string}")]
    public Task InEnvironment(string alias, string environment)
        => Make("connection", alias, new Dictionary<string, string>(StringComparer.Ordinal) { ["environment"] = _words.Expand(environment) });

    [When("the person reads the connection {string}")]
    public async Task Read(string alias)
        => _state.Last = await ConfigurationListCalls.Read(_state, "connection", _lists.Thing(alias).Name, CancellationToken.None).ConfigureAwait(false);

    [When("the person changes the environment of the connection {string} to {string}")]
    public Task Change(string alias, string environment)
        => ConfigurationListCalls.SetEnvironment(_state, _lists.Thing(alias).Name, _words.Expand(environment), CancellationToken.None);

    [Then("the connection shows the environment {string}")]
    public void ShowsEnvironment(string environment)
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        using var json = _state.Answered.Json();
        json.RootElement.GetProperty("environment").GetString().ShouldBe(_words.Expand(environment), _state.Answered.Body);
    }

    private async Task Make(string kind, string alias, IReadOnlyDictionary<string, string> fields)
    {
        var name = $"ScenarioList{Guid.NewGuid():N}"[..28];

        // Kept before the call: a thing that was made is removed even when its answer is not the one expected.
        _lists.Things[alias] = new ConfigurationListState.Made(kind, name, null, null);
        await ConfigurationListCalls.Create(_state, _lists, kind, name, null, fields, CancellationToken.None).ConfigureAwait(false);
    }
}
