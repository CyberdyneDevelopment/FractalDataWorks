using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Fdw.ServiceTypes;

using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
namespace Fdw.Services.Hosts;

/// <summary>
/// The hosting option set — one option per hosting implementation.
/// </summary>
/// <remarks>
/// Host is the earliest domain to come up, so its configuration is read through the
/// <c>ServerConfiguration</c> connection declared in <c>configurationSchema.json</c> rather than
/// <c>PlatformConfiguration</c>: a hosting pipeline has to exist before the platform store is
/// reachable.
/// </remarks>
[ServiceTypeCollection(
    typeof(HostTypeBase<IHostService, IHostImplementationConfiguration, IHostFactory<IHostService, IHostImplementationConfiguration>>),
    typeof(IHostType),
    typeof(HostTypes),
    ServiceInterface = typeof(IHostService),
    ServiceCategory = "Host")]
public partial class HostTypes : ServiceTypeCollectionBase<
    HostTypeBase<IHostService, IHostImplementationConfiguration, IHostFactory<IHostService, IHostImplementationConfiguration>>,
    IHostType>
{
    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    /// <remarks>
    /// The server tier (<c>ConnectionRoles.Server</c>), not the platform tier: how a host is put together
    /// (its CORS, forwarded headers, response buffering) is that host's own configuration, and two hosts on
    /// one platform are set up differently (FDW-956).
    /// </remarks>
    public static string ConfigurationConnection => ServerConnection.Name;

    /// <summary>The Implementation a Host domain row names: Host has exactly one.</summary>
    private const string HostImplementationName = "Host";

    /// <summary>Orders this collection's options by where their middleware belongs.</summary>
    /// <remarks>
    /// The default body cycles options in registration order, which for a request pipeline is
    /// whichever packages a host happened to reference first. Order here is not arbitrary --
    /// forwarded headers must be read before anything asks for the scheme -- so the collection
    /// sorts by the position each option declares. A host installs the whole pipeline by running
    /// this phase once and names no option.
    /// </remarks>
    static HostTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<HostConfigurationProvider>();
        AttachesAtStart<PipelineRunsConfigurationProvider>();

        // Why this replaces the base's default rather than appending onto it: this class owns its own
        // phase body (the STC001 analyzer enforces that distinction), so the cascade every option's
        // Register() runs as part of has to be reproduced here explicitly, the same way
        // ReferenceEndpoints.Endpoints loops its Groups. What's added at the end is the one thing no
        // option owns: the domain provider itself.
        Registration((builder, loggerFactory) =>
        {
            foreach (var option in Options)
            {
                var result = option.Register(builder, loggerFactory);
                if (!result.HasSucceeded(out var resultValue))
                {
                    return result;
                }
            }

            builder.Services.AddSingleton<IHostImplementationConfigurationProvider, HostImplementationConfigurationProvider>(sp =>
                new HostImplementationConfigurationProvider(
                    sp.GetService<ILogger<HostImplementationConfigurationProvider>>() ?? NullLogger<HostImplementationConfigurationProvider>.Instance,
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), HostTypes.ConfigurationConnection, "hst", "HostConfiguration"));

            builder.Services.TryAddSingleton<HostConfigurationProvider>(sp =>
            {
                var domain = new HostConfigurationProvider(
                    sp.GetService<ILogger<HostConfigurationProvider>>() ?? NullLogger<HostConfigurationProvider>.Instance,
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), HostTypes.ConfigurationConnection, "hst", "Host");

                // Host is a single-implementation domain, so one registration under its own name.
                // Without it the domain read finds its row and then has nothing to hand it to.
                domain.Register(HostImplementationName, sp.GetRequiredService<IHostImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IHostConfigurationProvider>(sp => sp.GetRequiredService<HostConfigurationProvider>());

            return RegisterPipelineRuns(builder, loggerFactory);
        });

        Initialization((host, loggerFactory) =>
        {
            foreach (var option in Options.OrderBy(o => o is IHostPipelinePosition ? 0 : 1).ThenBy(o => (o as IHostPipelinePosition)?.PipelinePosition))
            {
                var result = option.Initialize(host, loggerFactory);
                if (!result.HasSucceeded(out var resultValue))
                {
                    return result;
                }
            }

            return Result<IHost>.Succeeded(host);
        });
    }

    /// <summary>
    /// Registers the PipelineRuns domain, reads this host's row from it, and registers what the row states as the host's <see cref="IHostPipelineRuns"/>.
    /// </summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <returns>The builder, or the failure of the read that stops the host.</returns>
    /// <remarks>
    /// Read here, in the earliest domain, because the pipeline and run registrations that follow decide from it which background services the host runs:
    /// the operational store the host names and whether it takes up queued runs are the host's own setup, read on the server tier like its other rows.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<IHostApplicationBuilder> RegisterPipelineRuns(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        builder.Services.AddSingleton<IHostPipelineRunsConfigurationProvider, HostPipelineRunsConfigurationProvider>(sp =>
            new HostPipelineRunsConfigurationProvider(
                sp.GetService<ILogger<HostPipelineRunsConfigurationProvider>>() ?? NullLogger<HostPipelineRunsConfigurationProvider>.Instance,
                sp.GetRequiredService<IConfigurationGatewayProvider>(), HostTypes.ConfigurationConnection, "hst", "HostPipelineRunsConfiguration"));

        builder.Services.TryAddSingleton<PipelineRunsConfigurationProvider>(sp =>
        {
            var domain = new PipelineRunsConfigurationProvider(
                sp.GetService<ILogger<PipelineRunsConfigurationProvider>>() ?? NullLogger<PipelineRunsConfigurationProvider>.Instance,
                sp.GetRequiredService<IConfigurationGatewayProvider>(), HostTypes.ConfigurationConnection, "hst", "PipelineRuns");
            domain.Register(HostImplementationName, sp.GetRequiredService<IHostPipelineRunsConfigurationProvider>());
            return domain;
        });
        builder.Services.TryAddSingleton<IPipelineRunsConfigurationProvider>(sp => sp.GetRequiredService<PipelineRunsConfigurationProvider>());

        var runs = HostPipelineRunsStart.ReadAtRegistration(builder, loggerFactory);
        if (!runs.HasSucceeded(out var runsValue) || runsValue is not { } read)
        {
            return runs.PassUp<IHostApplicationBuilder>();
        }

        builder.Services.AddSingleton<IHostPipelineRuns>(read);
        builder.Services.AddSingleton<IOperationalStores>(new HostOperationalStores(read));
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }
}
