using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.SessionState.Clients.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.SessionState.Clients;

/// <summary>
/// HTTP-backed implementation of <see cref="ISessionStateService"/> for use in the UI.
/// Delegates to the session state API endpoints instead of accessing the database directly.
/// The userId parameter is derived from the bearer token on the server side and is not sent explicitly.
/// </summary>
public sealed class HttpSessionStateService : ISessionStateService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpSessionStateService> _logger;

    /// <summary>Initializes a new instance of <see cref="HttpSessionStateService"/>.</summary>
    public HttpSessionStateService(IHttpClientFactory httpClientFactory, ILogger<HttpSessionStateService>? logger = null)
    {
        _httpClient = httpClientFactory.CreateClient("SessionStateApi");
        _logger = logger ?? NullLogger<HttpSessionStateService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71001)]
    public async Task<Result<bool>> SaveState<T>(string userId, string key, T value, CancellationToken cancellationToken = default)
    {
        var body = new { Value = JsonSerializer.SerializeToElement(value, SerializerOptions) };
        var response = await _httpClient.PatchAsJsonAsync($"session-state/{Uri.EscapeDataString(key)}", body, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return Failure.From(SessionStateClientLog<HttpSessionStateService>.SaveFailed(_logger, key, (int)response.StatusCode));

        return Result<bool>.Succeeded(true);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71000)]
    public async Task<Result<T?>> GetState<T>(string userId, string key, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync($"session-state/{Uri.EscapeDataString(key)}", cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return Result<T?>.NoValue();

        if (!response.IsSuccessStatusCode)
            return Failure.From(SessionStateClientLog<HttpSessionStateService>.GetFailed(_logger, key, (int)response.StatusCode));

        var entry = await response.Content.ReadFromJsonAsync<SessionStateEntryResponse>(cancellationToken).ConfigureAwait(false);
        if (entry is null)
            return Result<T?>.NoValue();

        var value = entry.Value.Deserialize<T>(SerializerOptions);
        return value is null ? Result<T?>.NoValue() : Result<T?>.Succeeded(value);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71002)]
    public async Task<Result<bool>> DeleteState(string userId, string key, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.DeleteAsync($"session-state/{Uri.EscapeDataString(key)}", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            return Failure.From(SessionStateClientLog<HttpSessionStateService>.DeleteFailed(_logger, key, (int)response.StatusCode));

        return Result<bool>.Succeeded(true);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71003)]
    public async Task<Result<IReadOnlyList<string>>> GetAllKeys(string userId, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync("session-state", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return Failure.From(SessionStateClientLog<HttpSessionStateService>.GetAllKeysFailed(_logger, (int)response.StatusCode));

        var result = await response.Content.ReadFromJsonAsync<SessionStateKeysResponse>(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<string>>.Succeeded(result?.Keys ?? []);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(71004)]
    public async Task<Result<bool>> ClearAll(string userId, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.DeleteAsync("session-state", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return Failure.From(SessionStateClientLog<HttpSessionStateService>.ClearAllFailed(_logger, (int)response.StatusCode));

        return Result<bool>.Succeeded(true);
    }

    private sealed class SessionStateEntryResponse
    {
        public string Key { get; set; } = string.Empty;
        public JsonElement Value { get; set; }
    }

    private sealed class SessionStateKeysResponse
    {
        public IReadOnlyList<string> Keys { get; set; } = [];
    }
}
