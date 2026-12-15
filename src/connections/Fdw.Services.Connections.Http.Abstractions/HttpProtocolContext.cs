using Fdw.Configuration;
using Fdw.Data.Abstractions;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Http.Abstractions;

/// <summary>
/// Context passed to HTTP protocol implementations containing configuration and resolved secrets.
/// </summary>
/// <remarks>
/// <para>
/// This context is built once at connection creation time by the factory and passed
/// to all protocol method calls. It captures:
/// <list type="bullet">
/// <item><description>Configuration - HTTP connection settings</description></item>
/// <item><description>LoggerFactory - For creating protocol-specific loggers</description></item>
/// <item><description>Resolved secrets - Certificates, passwords, API keys resolved at creation</description></item>
/// </list>
/// </para>
/// <para>
/// Secrets are resolved once during connection creation to avoid repeated lookups
/// on every request. This follows the same pattern as MsSqlProcessorContext.
/// </para>
/// </remarks>
/// <param name="Configuration">The HTTP connection configuration.</param>
/// <param name="LoggerFactory">The logger factory for creating protocol loggers.</param>
/// <param name="ResolvedCertificate">X.509 certificate resolved from secret manager (for WS-Security).</param>
/// <param name="ResolvedPassword">Password resolved from secret manager.</param>
/// <param name="ResolvedApiKey">The key credential resolved from the secret manager: an API key (ApiKey) or a
/// bearer token (Bearer). The connection's AuthenticationType decides the header it is sent in.</param>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
public readonly record struct HttpProtocolContext(
    IGenericConfiguration Configuration,
    ILoggerFactory LoggerFactory,
    X509Certificate2? ResolvedCertificate,
    string? ResolvedPassword,
    string? ResolvedApiKey)
{
    private readonly ILoggerFactory? _loggerFactory = LoggerFactory;

    /// <summary>
    /// Gets the logger factory the protocols create their loggers from: the one the context was built with, or the null logger
    /// factory for a context made with <c>default</c>, so a failure a protocol logs never throws for want of a factory (FDW-9012).
    /// </summary>
    /// <remarks>
    /// Why at the context and not at each call site: a record struct can always be made with <c>default</c>, so every protocol
    /// call that logs would otherwise need the same guard.
    /// </remarks>
    public ILoggerFactory LoggerFactory
    {
        get => _loggerFactory ?? NullLoggerFactory.Instance;
        init => _loggerFactory = value;
    }

    /// <summary>
    /// Gets a value indicating whether the request is one page of a read the connection's reader pages itself (FDW-4938): the reader writes
    /// each page's position in the paging style the connection states, so the protocol writes no window of a query's paging into it.
    /// </summary>
    public bool PagedByReader { get; init; }

    /// <summary>
    /// Gets the container the request is for (FDW-5562), so the paging style a container states for itself is the one the request's window is written in.
    /// Null for a request that is not of a container.
    /// </summary>
    public IStorageContainer? Container { get; init; }
}
