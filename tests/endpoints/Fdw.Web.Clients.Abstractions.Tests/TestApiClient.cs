using System.Net.Http;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.Clients.Abstractions.Tests;

internal sealed class TestApiClient : ApiClientBase
{
    public TestApiClient(HttpClient httpClient, ILogger<ApiClientBase> logger)
        : base(httpClient, logger) { }

    public new Task<Result<T>> Get<T>(string path, CancellationToken ct = default)
        => base.Get<T>(path, ct);

    public new Task<Result<IReadOnlyList<T>>> GetList<T>(string path, CancellationToken ct = default)
        => base.GetList<T>(path, ct);

    public new Task<Result<TResponse>> Post<TRequest, TResponse>(string path, TRequest request, CancellationToken ct = default)
        => base.Post<TRequest, TResponse>(path, request, ct);

    public new Task<Result> Post<TRequest>(string path, TRequest request, CancellationToken ct = default)
        => base.Post<TRequest>(path, request, ct);

    public new Task<Result> Post(string path, CancellationToken ct = default)
        => base.Post(path, ct);

    public new Task<Result<TResponse>> PostWithResponse<TResponse>(string path, CancellationToken ct = default)
        => base.PostWithResponse<TResponse>(path, ct);

    public new Task<Result> Patch<TRequest>(string path, TRequest request, CancellationToken ct = default)
        => base.Patch<TRequest>(path, request, ct);

    public new Task<Result<TResponse>> Patch<TRequest, TResponse>(string path, TRequest request, CancellationToken ct = default)
        => base.Patch<TRequest, TResponse>(path, request, ct);

    public new Task<Result> Delete(string path, CancellationToken ct = default)
        => base.Delete(path, ct);
}
