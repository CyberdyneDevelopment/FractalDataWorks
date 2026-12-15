using System.Net.Http;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Clients.Providers;
using Fdw.Web.Clients.Abstractions.Registration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Pipelines.Clients;

/// <summary>
/// Implementation for the Pipeline Job API client: the <see cref="IPipelineJobClientProvider"/>, which gives a job client over any named HTTP
/// connection, the PipelineJobDispatch domain that names this host's default connection, and <see cref="IPipelineJobClient"/> over that default.
/// </summary>
/// <remarks>
/// No connection name is held here. A caller names the connection, or the host's PipelineJobDispatch row (server tier, read through
/// <see cref="ServerConnection"/>) names it. A host that declares no server connection holds no such row: it is given clients over named
/// connections only, and asking it for the default is a failure that says so.
/// </remarks>
// TClient uniquely identifies this option — ServiceTypeBase.Id is computed from typeof(TService).FullName + typeof(TFactory).FullName
[Implementation(typeof(ApiClientTypes), "PipelineJobClient")]
public sealed class PipelineJobClientType : ApiClientTypeBase<IPipelineJobClient>
{
    private const string DispatchPath = "pipe";
    private const string DispatchDomain = "PipelineJobDispatch";
    private const string DispatchImplementationContainer = "PipelineJobDispatchConfiguration";

    /// <summary>
    /// Initializes a new instance of the <see cref="PipelineJobClientType"/> class.
    /// </summary>
    public PipelineJobClientType() : base("PipelineJobClient", "Pipeline Job API Client")
    {
        Configuration(builder =>
        {
            ApiEndpointRegistration.RegisterApiHttpClientServices(builder.Services);
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<HttpClientFactoryOptions>, PipelineJobHttpClientOptions>());
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

        Registration((builder, loggerFactory) =>
        {
            if (ServerConnection.IsDeclared)
            {
                RegisterDispatch(builder.Services);
                AttachesAtStart<IPipelineJobDispatchConfigurationProvider>();
            }

            builder.Services.TryAddSingleton<IPipelineJobClientProvider>(sp => new PipelineJobClientProvider(
                sp,
                sp.GetRequiredService<IHttpClientFactory>(),
                sp.GetService<IPipelineJobDispatchConfigurationProvider>(),
                sp.GetService<ILoggerFactory>()));
            builder.Services.AddScoped<IPipelineJobClient, DefaultConnectionPipelineJobClient>();
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
    }

    private static void RegisterDispatch(IServiceCollection services)
    {
        services.TryAddSingleton<IPipelineJobDispatchImplementationConfigurationProvider>(sp =>
            new PipelineJobDispatchImplementationConfigurationProvider(
                sp.GetService<ILogger<PipelineJobDispatchImplementationConfigurationProvider>>() ?? NullLogger<PipelineJobDispatchImplementationConfigurationProvider>.Instance,
                sp.GetRequiredService<IConfigurationGatewayProvider>(), ServerConnection.Name, DispatchPath, DispatchImplementationContainer));
        services.TryAddSingleton<PipelineJobDispatchConfigurationProvider>(sp =>
        {
            var domain = new PipelineJobDispatchConfigurationProvider(
                sp.GetService<ILogger<PipelineJobDispatchConfigurationProvider>>() ?? NullLogger<PipelineJobDispatchConfigurationProvider>.Instance,
                sp.GetRequiredService<IConfigurationGatewayProvider>(), ServerConnection.Name, DispatchPath, DispatchDomain);
            domain.Register(DispatchDomain, sp.GetRequiredService<IPipelineJobDispatchImplementationConfigurationProvider>());
            return domain;
        });
        services.TryAddSingleton<IPipelineJobDispatchConfigurationProvider>(sp => sp.GetRequiredService<PipelineJobDispatchConfigurationProvider>());
    }
}
