namespace Fdw.Operations.Clients;

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Clients.Models;
using Fdw.Results;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

/// <summary>
/// API client for the policy routes (FDW-9493; it replaces the escalation policy client): read, create and delete a policy, and release its holds. An escalation policy is a
/// policy of the type <c>Alert</c>.
/// </summary>
public class PolicyApiClient : ApiClientBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PolicyApiClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public PolicyApiClient(HttpClient httpClient, ILogger<PolicyApiClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <summary>Gets a policy by its Id, with its type's configuration.</summary>
    /// <param name="id">The policy's Id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the policy.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<PolicyPayload>> GetPolicy(Guid id, CancellationToken ct = default)
        => Get<PolicyPayload>($"policies/{id}", ct);

    /// <summary>Creates a policy.</summary>
    /// <param name="request">The policy: its name, description, type and the type's configuration.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the created policy.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<PolicyPayload>> CreatePolicy(PolicyPayload request, CancellationToken ct = default)
        => Post<PolicyPayload, PolicyPayload>("policies", request, ct);

    /// <summary>Deletes a policy; refused while a rule fires it.</summary>
    /// <param name="id">The policy's Id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating whether the deletion succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> DeletePolicy(Guid id, CancellationToken ct = default)
        => Delete($"policies/{id}", ct);

    /// <summary>Releases the open holds of a policy.</summary>
    /// <param name="id">The policy's Id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating whether the release succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> ReleasePolicy(Guid id, CancellationToken ct = default)
        => Post($"policies/{id}/release", ct);
}
