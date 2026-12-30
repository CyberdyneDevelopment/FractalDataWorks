using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What one scenario made on the host, and the way it asks the host.</summary>
internal sealed class ScenarioState : IDisposable
{
    private readonly HttpClient _client = new();

    // Why: every name a scenario writes is its own, so a run never meets what an earlier run left, an alert's cooldown included.
    internal string Suffix { get; } = Guid.NewGuid().ToString("N");

    // The scenario's Alert policy, which its alerting rules refer to.
    internal Guid? AlertPolicyId { get; set; }

    // Every policy the scenario made, removed at its end (FDW-9493).
    internal List<Guid> Policies { get; } = [];

    internal Guid AlertPolicy => AlertPolicyId ?? throw new InvalidOperationException("The scenario alerts before it makes its Alert policy.");

    internal Subject? Pipeline { get; set; }

    internal Dictionary<string, Subject> Components { get; } = new(StringComparer.Ordinal);

    // The names the scenario's text uses for its evaluations, with the names they have on the host.
    internal Dictionary<string, string> Evaluations { get; } = new(StringComparer.Ordinal);

    internal List<Attachment> Attachments { get; } = [];

    // The alert a scenario found under each of its evaluations.
    internal Dictionary<string, Subject> Alerted { get; } = new(StringComparer.Ordinal);

    internal RunRecord? Run { get; set; }

    internal Subject RunPipeline => Pipeline ?? throw new InvalidOperationException("The scenario uses its pipeline before it makes one.");

    internal Subject Component(string name) =>
        Components.TryGetValue(name, out var component) ? component : throw new InvalidOperationException($"The scenario's pipeline has no component '{name}'.");

    internal string Evaluation(string alias) =>
        Evaluations.TryGetValue(alias, out var name) ? name : throw new InvalidOperationException($"The scenario made no evaluation '{alias}'.");

    public void Dispose() => _client.Dispose();

    // The token is read at each call and written nowhere: a failure shows the route, the status and the body. A call is made as the person whose
    // token the variable holds; the scenario's person unless another is stated.
    internal async Task<Answer> SendAsync(
        HttpMethod method, string route, object? body, CancellationToken cancellationToken, string tokenVariable = ScenarioHost.TokenVariable,
        string addressVariable = ScenarioHost.AddressVariable)
    {
        using var request = new HttpRequestMessage(method, new Uri(new Uri(ScenarioHost.Required(addressVariable)), "/api/v1" + route));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ScenarioHost.Required(tokenVariable));
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        return await Sent(request, cancellationToken).ConfigureAwait(false);
    }

    // A call that carries no bearer token: a webhook call, which its secret proves.
    internal async Task<Answer> CallWithHeaderAsync(string route, string header, string value, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(ScenarioHost.Required(ScenarioHost.AddressVariable)), "/api/v1" + route));
        request.Headers.Add(header, value);
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        return await Sent(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Answer> Sent(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return new Answer((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
    }

    internal async Task<Answer> ExpectAsync(
        HttpMethod method, string route, object? body, int[] statuses, CancellationToken cancellationToken, string tokenVariable = ScenarioHost.TokenVariable)
    {
        var answer = await SendAsync(method, route, body, cancellationToken, tokenVariable).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf(statuses, $"{method} {route} answered {answer.Status}: {answer.Body}");
        return answer;
    }
}
