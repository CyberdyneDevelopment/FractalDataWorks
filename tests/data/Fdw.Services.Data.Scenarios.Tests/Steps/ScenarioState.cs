using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// What one scenario shares between its steps: the person asking, the last answer and the containers it wrote to, so the
/// after-scenario hook removes what the scenario added. Reqnroll gives each scenario its own instance.
/// </summary>
internal sealed class ScenarioState : System.IDisposable
{
    private readonly HttpClient _client = new();
    private readonly HashSet<string> _writtenContainers = new(System.StringComparer.Ordinal);

    internal Permission? Person { get; set; }

    internal bool UseHostWithoutTable { get; set; }

    internal bool UseHostWithoutLanguage { get; set; }

    internal Answer? Last { get; set; }

    internal Answer Answered => Last ?? throw new System.InvalidOperationException("The scenario checks an answer before it asks for one.");

    internal IReadOnlyCollection<string> WrittenContainers => _writtenContainers;

    public void Dispose() => _client.Dispose();

    internal void Wrote(string container) => _writtenContainers.Add(container);

    internal static string ContainerBase(string container) =>
        $"{ListSearchCalls.Routes}/datastores/{ScenarioHost.Required(ScenarioHost.DataStoreVariable)}/paths/{ScenarioHost.Required(ScenarioHost.PathVariable)}/containers/{container}";

    internal Task<Answer> SendAsync(HttpMethod method, string relativeUrl, string? json, CancellationToken cancellationToken) =>
        Person is { } person
            ? SendAsAsync(person, method, relativeUrl, json, cancellationToken)
            : throw new System.InvalidOperationException("The scenario sends a request before it says who asks. Start it with a step that names a person.");

    internal Task<Answer> SendAsAsync(Permission person, HttpMethod method, string relativeUrl, string? json, CancellationToken cancellationToken) =>
        SendWithTokenAsync(ScenarioHost.Required(ScenarioHost.TokenVariable(person)), method, relativeUrl, json, cancellationToken);

    /// <summary>Sends a request with a token the scenario was given by the host, such as the one a tenant switch answers. Never write the token to a message.</summary>
    internal Task<Answer> SendWithTokenAsync(string token, HttpMethod method, string relativeUrl, string? json, CancellationToken cancellationToken) =>
        SendRequestAsync(new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token), method, relativeUrl, json, cancellationToken);

    /// <summary>Sends a request of a person who is not signed in, such as a sign-in.</summary>
    internal Task<Answer> SendWithoutTokenAsync(HttpMethod method, string relativeUrl, string? json, CancellationToken cancellationToken) =>
        SendRequestAsync(null, method, relativeUrl, json, cancellationToken);

    private async Task<Answer> SendRequestAsync(
        System.Net.Http.Headers.AuthenticationHeaderValue? authorization, HttpMethod method, string relativeUrl, string? json, CancellationToken cancellationToken)
    {
        var host = ScenarioHost.Required(Address());
        using var request = new HttpRequestMessage(method, new System.Uri(new System.Uri(host), relativeUrl));
        request.Headers.Authorization = authorization;
        if (json is not null)
            request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return new Answer((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
    }

    private string Address()
    {
        if (UseHostWithoutTable)
            return ScenarioHost.AddressWithoutTableVariable;
        return UseHostWithoutLanguage ? ScenarioHost.AddressWithoutLanguageVariable : ScenarioHost.AddressVariable;
    }
}
