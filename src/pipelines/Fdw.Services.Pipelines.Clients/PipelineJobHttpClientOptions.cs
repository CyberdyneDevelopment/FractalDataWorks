using System;
using Fdw.Web.Clients.Abstractions.Registration;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Pipelines.Clients;

/// <summary>
/// Configures the named HTTP client of a pipeline job client over any connection, as <see cref="ApiEndpointRegistration.AddApiHttpClient"/>
/// configures a client registered at start: the connection's address, the allowed-address handler and the bearer-token handler.
/// </summary>
/// <remarks>
/// A job client's connection is chosen at runtime, from configuration, so its client cannot be registered by name at start. Its factory
/// name is <see cref="ClientName"/> of the connection, which no client registered at start shares, so no other client is configured twice.
/// </remarks>
public sealed class PipelineJobHttpClientOptions : IConfigureNamedOptions<HttpClientFactoryOptions>
{
    private static readonly string Prefix = string.Concat(typeof(PipelineJobHttpClient).FullName, "/");

    private readonly IServiceProvider _services;

    /// <summary>Initializes a new instance of the <see cref="PipelineJobHttpClientOptions"/> class.</summary>
    /// <param name="services">The service provider the connection is read through.</param>
    public PipelineJobHttpClientOptions(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>Gets the HTTP client factory name of the job client over <paramref name="connectionName"/>.</summary>
    /// <param name="connectionName">The connection the client is sent over.</param>
    /// <returns>The factory name.</returns>
    public static string ClientName(string connectionName) => string.Concat(Prefix, connectionName);

    /// <inheritdoc/>
    public void Configure(string? name, HttpClientFactoryOptions options)
    {
        if (name is null || !name.StartsWith(Prefix, StringComparison.Ordinal) || name.Length == Prefix.Length)
            return;

        ApiEndpointRegistration.ConfigureApiHttpClient(options, name.Substring(Prefix.Length), _services);
    }

    /// <inheritdoc/>
    public void Configure(HttpClientFactoryOptions options) => Configure(Options.DefaultName, options);
}
