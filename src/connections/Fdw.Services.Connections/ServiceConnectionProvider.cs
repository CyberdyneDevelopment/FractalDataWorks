using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Results;
using Fdw.ServiceTypes;

namespace Fdw.Services.Connections;

/// <summary>
/// Default implementation of <see cref="IServiceConnectionProvider"/>.
/// Manages framework-internal connections (e.g., ConfigurationDb) that are pre-registered
/// at bootstrap time rather than loaded from a database-backed configuration source.
/// </summary>
/// <remarks>
/// <para>
/// Unlike <see cref="ConnectionProvider"/>, this provider does not use IOptionsMonitor
/// because framework connections are stable for the process lifetime — they are established
/// once during bootstrap before the configuration system is fully initialised.
/// </para>
/// <para>
/// Connections are registered via <see cref="Register(string, IGenericConnection)"/> and
/// cached in a thread-safe <see cref="ConcurrentDictionary{TKey, TValue}"/>.
/// Attempting to register the same name twice emits a Warning and is a no-op.
/// </para>
/// </remarks>
public sealed class ServiceConnectionProvider : IServiceConnectionProvider, IDisposable
{
    private readonly ILogger<ServiceConnectionProvider> _logger;
    private readonly ConcurrentDictionary<string, IGenericConnection> _registry =
        new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceConnectionProvider"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public ServiceConnectionProvider(ILogger<ServiceConnectionProvider>? logger = null)
    {
        _logger = logger ?? NullLogger<ServiceConnectionProvider>.Instance;
    }

    /// <summary>
    /// Registers a framework connection under the specified name.
    /// If the name is already registered this call is a no-op (emits a Warning).
    /// </summary>
    /// <param name="name">The logical name for the connection (case-insensitive).</param>
    /// <param name="connection">The pre-created connection instance.</param>
    public void Register(string name, IGenericConnection connection)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentNullException(nameof(name));

        ServiceConnectionProviderLog<ServiceConnectionProvider>.Registering(_logger, name);

        if (!_registry.TryAdd(name, connection))
        {
            ServiceConnectionProviderLog<ServiceConnectionProvider>.AlreadyRegistered(_logger, name);
            return;
        }

        ServiceConnectionProviderLog<ServiceConnectionProvider>.Registered(_logger, name);
    }

    /// <summary>
    /// Gets a service connection by name.
    /// Returns <see cref="Result{T}"/> Failure if the name is not registered.
    /// </summary>
    /// <param name="name">The connection name (case-insensitive).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the connection, or a failure message.</returns>
    [ReturnsResultCodes(31003)]
    public Task<Result<IGenericConnection>> Get(string name, CancellationToken cancellationToken = default)
    {
        if (_registry.TryGetValue(name, out var connection))
        {
            ServiceConnectionProviderLog<ServiceConnectionProvider>.CacheHit(_logger, name);
            return Task.FromResult(Result<IGenericConnection>.Succeeded(connection));
        }

        ServiceConnectionProviderLog<ServiceConnectionProvider>.CacheMiss(_logger, name);
        return Task.FromResult<Result<IGenericConnection>>(Failure.From(ServiceConnectionProviderLog<ServiceConnectionProvider>.ConnectionNotFound(_logger, name)));
    }

    /// <summary>
    /// Gets a service connection by GUID.
    /// Framework connections are name-keyed — GUID lookup is not supported.
    /// Always returns a failure result.
    /// </summary>
    /// <param name="id">The connection GUID (not used for framework connections).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A failure result indicating GUID lookup is not supported.</returns>
    [ReturnsResultCodes(31003)]
    public Task<Result<IGenericConnection>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result<IGenericConnection>>(Failure.From(ServiceConnectionProviderLog<ServiceConnectionProvider>.ConnectionNotFound(_logger, id.ToString())));
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<IGenericConnection>>> Get(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IGenericConnection> connections = _registry.Values.ToList();
        return Task.FromResult(Result<IReadOnlyList<IGenericConnection>>.Succeeded(connections));
    }

    /// <summary>
    /// Gets a pre-registered framework connection matching the supplied configuration.
    /// </summary>
    [ReturnsResultCodes(31003)]
    public Task<Result<IGenericConnection>> Get(IGenericConfiguration configuration, CancellationToken cancellationToken = default)
    {
        // A connection is resolved by name, and the name is the domain record's.
        if (configuration is not IDomainConfiguration domain || string.IsNullOrWhiteSpace(domain.Name))
        {
            return Task.FromResult<Result<IGenericConnection>>(Failure.From(ServiceConnectionProviderLog<ServiceConnectionProvider>.ConnectionNotFound(_logger, "(null configuration)")));
        }

        return Get(domain.Name, cancellationToken);
    }




    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        foreach (var entry in _registry)
        {
            if (entry.Value is IDisposable disposable)
            {
                try
                {
                    disposable.Dispose();
                }
#pragma warning disable CA1031 // Do not catch general exception types — must not throw during disposal
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    ServiceConnectionProviderLog<ServiceConnectionProvider>.DisposeConnectionFailed(_logger, ex, entry.Key);
                }
            }
        }

        _registry.Clear();
    }

    [ReturnsResultCodes(90002, 91010)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result<T> CastResult<T>(Result<IGenericConnection> result)
    {
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<T>();

        if (resultValue is T typed)
            return Result<T>.Succeeded(typed, [.. result.Messages]);

        var expectedType = typeof(T).Name;
        var actualType = resultValue?.GetType().Name ?? ConnectionPlaceholders.NoValue;
        return Failure.From(ServicesResultCodes.ByName("ServiceCastFailed"), _logger,
            ResultDetails.Create("ExpectedType", expectedType, "ActualType", actualType));
    }
}
