using System;
using Fdw.Aegis;
using Fdw.Aegis.Abstractions;
using Fdw.Aegis.Configuration;
using Fdw.Aegis.Targets;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Aegis.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Http;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.SecretManagers;
using Fdw.Services.Settings;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Aegis.McpServer;

/// <summary>
/// Shared DI wiring for the Aegis Gateway MCP host. The entry point lives in reference-servicetypes and
/// drives these phases; the non-exposure test suite composes the identical, real registration graph against an
/// in-memory <see cref="ConfigurationSchema"/> (pointed at a test stub) instead of duplicating it.
/// </summary>
public static class AegisHostRegistration
{
    /// <summary>
    /// Phase 1a (before Build): binds the one ServiceTypeCollection this ConfigurationDb-free host
    /// drives — <see cref="SecretManagerTypes"/>, which registers the
    /// <c>IDomainServiceProvider&lt;ISecretManager, SecretManagerConfiguration&gt;</c> the
    /// <see cref="AegisInjector"/> resolves secret managers through.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null)
    {
        var logger = Logger(loggerFactory);
        AegisLog<AegisToolService>.HostPhaseStarting(logger, nameof(Configure));

        var result = SecretManagerTypes.Configure(builder, loggerFactory);
        if (result.IsFailure)
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(Configure), result.CurrentMessage);
            return result;
        }

        AegisLog<AegisToolService>.HostPhaseCompleted(logger, nameof(Configure));
        return result;
    }

    // The connection the AegisCommand domain's rows are read from: the host's declared platform connection.
    private static string AegisConfigurationConnection => PlatformConnection.Name;

    // A static class owns no logger, so the lines belong to the service this host exists for; their category stays this class.
    private static ILogger<AegisToolService> Logger(ILoggerFactory? loggerFactory) =>
        loggerFactory?.CreateLogger(typeof(AegisHostRegistration)).ForOwner<AegisToolService>()
        ?? NullLogger<AegisToolService>.Instance;

    /// <summary>
    /// Phase 1b (before Build): registers <see cref="SecretManagerTypes"/>' required services, one
    /// named <see cref="System.Net.Http.HttpClient"/> per declared HTTP connection, the AegisCommand
    /// domain with its PreApproved and AdHoc providers, and the Aegis injector pipeline itself.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ConfigurationSchema schema, ILoggerFactory? loggerFactory = null)
    {

        var logger = Logger(loggerFactory);
        AegisLog<AegisToolService>.HostPhaseStarting(logger, nameof(Register));

        var secretManagersRegistered = SecretManagerTypes.Register(builder, loggerFactory);
        if (!secretManagersRegistered.HasSucceeded(out _))
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(Register), secretManagersRegistered.CurrentMessage);
            return secretManagersRegistered;
        }

        builder.Services.TryAddSingleton(sp => new Lazy<IConfigurationGateway>(() => sp.GetRequiredService<IConfigurationGateway>()));

        foreach (var connection in schema.Connections)
        {
            if (connection is HttpConnectionConfigurationBase http)
            {
                var baseUrl = http.BaseUrl;
                builder.Services.AddHttpClient(connection.Name, client => client.BaseAddress = new Uri(baseUrl));
            }
        }

        // The declared commands are a domain: AegisCommand rows, each naming the implementation --
        // PreApproved or AdHoc -- whose row carries the command. All three read the connection
        // the host declared as its platform connection.
        builder.Services.TryAddSingleton(sp => new PreApprovedCommandConfigurationProvider(
            sp.GetRequiredService<ILogger<PreApprovedCommandConfigurationProvider>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(),
            AegisConfigurationConnection, "aegis", "PreApprovedCommandConfiguration"));
        builder.Services.TryAddSingleton(sp => new AdHocCommandConfigurationProvider(
            sp.GetRequiredService<ILogger<AdHocCommandConfigurationProvider>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(),
            AegisConfigurationConnection, "aegis", "AdHocCommandConfiguration"));
        builder.Services.TryAddSingleton<IAegisCommandConfigurationProvider>(sp =>
        {
            var domain = new AegisCommandConfigurationProvider(
                sp.GetRequiredService<ILogger<AegisCommandConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                AegisConfigurationConnection, "aegis", "AegisCommand");
            domain.Register(ApprovalPolicyTypes.PreApproved.Name, sp.GetRequiredService<PreApprovedCommandConfigurationProvider>());
            domain.Register(ApprovalPolicyTypes.AdHoc.Name, sp.GetRequiredService<AdHocCommandConfigurationProvider>());
            return domain;
        });


        builder.Services.AddScoped<IApprovalPolicyEvaluator, PreApprovedPolicyEvaluator>();
        builder.Services.AddScoped<IAegisInjectionTarget, HttpHeaderInjectionTarget>();
        builder.Services.AddScoped<AegisInjector>();

        AegisLog<AegisToolService>.HostPhaseCompleted(logger, nameof(Register));
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Phase 2 (after Build): wires <see cref="SecretManagerTypes"/> factories into its provider, so
    /// <c>ISecretManagerProvider.Get(name)</c> resolves a logical name with zero ConfigurationDb access.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why name resolution is not an Aegis-side directory: turning a name into a configuration is the
    /// domain provider's job, not the injector's, so <c>AegisInjector</c> holds no directory and names no
    /// specific secret manager.
    /// </para>
    /// <para>
    /// The <see cref="ISecretManagerConfigurationProvider"/> that <see cref="SecretManagerTypes"/> registers
    /// reads through <see cref="IConfigurationGatewayProvider"/>, as do the three AegisCommand providers. The
    /// host supplies that gateway by running <see cref="RegisterConfigurationSource"/> first: the rows come
    /// from a declared connection (FDW-1119), not from a source Aegis owns.
    /// </para>
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null)
    {
        var logger = Logger(loggerFactory);
        AegisLog<AegisToolService>.HostPhaseStarting(logger, nameof(Initialize));

        var secretManagersInitialized = SecretManagerTypes.Initialize(host, loggerFactory);
        if (!secretManagersInitialized.HasSucceeded(out _))
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(Initialize), secretManagersInitialized.CurrentMessage);
            return secretManagersInitialized;
        }

        // The command domain Register builds, built here so a refused attach stops the host at start, not at the first command (FDW-8314).
        var attached = DomainAttachments.Check(host, loggerFactory, [typeof(IAegisCommandConfigurationProvider)], nameof(AegisHostRegistration));
        if (!attached.HasSucceeded(out _))
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(Initialize), attached.CurrentMessage);
            return attached;
        }

        AegisLog<AegisToolService>.HostPhaseCompleted(logger, nameof(Initialize));
        return Result<IHost>.Succeeded(host);
    }

    /// <summary>
    /// Phase 1c (before Build): registers the connection domain and the configuration gateway over the schema file.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The configuration source is a connection: the gateway builds from the schema's declared connection through its
    /// connection type's own factory, so nothing here knows what kind of store holds the rows. The caller names the
    /// schema file, and the schema declares which connection plays each role (<c>ConnectionRoles</c>): this host
    /// declares one connection as both Platform and Server, so every configuration domain reads its rows from it.
    /// There is no default for either, and a schema that declares no roles fails the gateway's registration.
    /// </para>
    /// <para>
    /// Why the connection domain is registered whole: it is what puts each connection type's factory in the container,
    /// and the gateway builds from that factory. Its health monitor finds no connection container in a store that
    /// declares none and idles, which is the state this host is in. The monitor opens a scope under a system
    /// authentication context, so the accessor it resolves is registered here too.
    /// </para>
    /// <para>
    /// Why the Settings service type is registered too (FDW-4459): the connection and data store domains ask the cross-tenant change policy it registers, and a host without it is refused at
    /// initialization with the domain's own coded message. This host has no tenants, so the policy never reads a setting; it is registered so the domains find the one they ask.
    /// </para>
    /// <para>
    /// Why the Descriptions service type is registered too (FDW-6208): the connection and secret manager domains write each description with the descriptions writer it registers, and a host without it is
    /// refused at initialization with the domain's own coded message (CONNECTIONS-60381, SECRETMGR-60391). This host never saves a connection or a secret manager, so the writer is never called; it is
    /// registered so the domains find the one they ask. It reads nothing from the configuration store until a description is read or written.
    /// </para>
    /// </remarks>
    /// <param name="builder">The host application builder.</param>
    /// <param name="schemaFileName">The schema file, resolved against the application base directory.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    /// <returns>The builder, or the failure of the phase that stopped.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHostApplicationBuilder> RegisterConfigurationSource(
        IHostApplicationBuilder builder,
        string schemaFileName,
        ILoggerFactory? loggerFactory = null)
    {
        var logger = Logger(loggerFactory);
        AegisLog<AegisToolService>.HostPhaseStarting(logger, nameof(RegisterConfigurationSource));

        ConfigurationGatewayTypes.SchemaFileName = schemaFileName;

        builder.Services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();

        var connectionsConfigured = ConnectionTypes.Configure(builder, loggerFactory);
        var connectionsRegistered = !connectionsConfigured.HasSucceeded(out _)
            ? connectionsConfigured
            : ConnectionTypes.Register(builder, loggerFactory);
        var gatewayConfigured = !connectionsRegistered.HasSucceeded(out _)
            ? connectionsRegistered
            : ConfigurationGatewayTypes.Configure(builder, loggerFactory);
        var gatewayRegistered = !gatewayConfigured.HasSucceeded(out _)
            ? gatewayConfigured
            : ConfigurationGatewayTypes.Register(builder, loggerFactory);
        var settingsConfigured = !gatewayRegistered.HasSucceeded(out _)
            ? gatewayRegistered
            : SettingsServiceTypes.Configure(builder, loggerFactory);
        var settingsRegistered = !settingsConfigured.HasSucceeded(out _)
            ? settingsConfigured
            : SettingsServiceTypes.Register(builder, loggerFactory);
        var descriptionsConfigured = !settingsRegistered.HasSucceeded(out _)
            ? settingsRegistered
            : DescriptionServiceTypes.Configure(builder, loggerFactory);
        var descriptionsRegistered = !descriptionsConfigured.HasSucceeded(out _)
            ? descriptionsConfigured
            : DescriptionServiceTypes.Register(builder, loggerFactory);
        if (descriptionsRegistered.IsFailure)
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(RegisterConfigurationSource), descriptionsRegistered.CurrentMessage);
            return descriptionsRegistered;
        }

        AegisLog<AegisToolService>.HostPhaseCompleted(logger, nameof(RegisterConfigurationSource));
        return descriptionsRegistered;
    }

    /// <summary>
    /// Phase 2a (after Build): wires each registered connection type's provider into the connection domain, so a
    /// declared connection's factory and configuration provider are reachable.
    /// </summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    /// <returns>The host, or the failure of the phase that stopped.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHost> InitializeConfigurationSource(IHost host, ILoggerFactory? loggerFactory = null)
    {
        var logger = Logger(loggerFactory);
        AegisLog<AegisToolService>.HostPhaseStarting(logger, nameof(InitializeConfigurationSource));

        var connectionsInitialized = ConnectionTypes.Initialize(host, loggerFactory);
        var gatewayInitialized = !connectionsInitialized.HasSucceeded(out _)
            ? connectionsInitialized
            : ConfigurationGatewayTypes.Initialize(host, loggerFactory);
        var descriptionsInitialized = !gatewayInitialized.HasSucceeded(out _)
            ? gatewayInitialized
            : DescriptionServiceTypes.Initialize(host, loggerFactory);
        if (descriptionsInitialized.IsFailure)
        {
            AegisLog<AegisToolService>.HostPhaseFailed(logger, nameof(InitializeConfigurationSource), descriptionsInitialized.CurrentMessage);
            return descriptionsInitialized;
        }

        AegisLog<AegisToolService>.HostPhaseCompleted(logger, nameof(InitializeConfigurationSource));
        return descriptionsInitialized;
    }
}
