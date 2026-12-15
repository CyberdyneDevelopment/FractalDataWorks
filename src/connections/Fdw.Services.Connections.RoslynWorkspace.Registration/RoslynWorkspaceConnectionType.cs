using Fdw.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.SecretManagers.Abstractions;
using System;
using Fdw.Services.Results;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Data.Abstractions;
using Fdw.Workspace.Roslyn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Results;
using Fdw.Services.Connections.RoslynWorkspace.Validation;

namespace Fdw.Services.Connections.RoslynWorkspace.Registration;

/// <summary>
/// Connection type definition for RoslynWorkspace connections.
/// Registers <see cref="IRoslynWorkspaceConnectionFactory"/> and binds
/// <see cref="RoslynWorkspaceConnectionConfiguration"/> from <c>Connections:RoslynWorkspace</c>.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), "RoslynWorkspace")]
public sealed class RoslynWorkspaceConnectionType
    : ConnectionTypeBase<IGenericConnection, IRoslynWorkspaceConnectionFactory, RoslynWorkspaceConnectionConfiguration>
{

    /// <summary>
    /// Gets the tuning defaults this type carries (FDW-3823, Mike: "the thing you select carries it"), ModeName Snapshot: a configuration that states its own
    /// value uses it, and a host can change one at registration with ServiceTypeDefaults.Override. What the caller chooses (where it connects,
    /// which schema, how it authenticates, whether it trusts a certificate) has no default.
    /// </summary>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults
        => _declaredDefaults ??= ServiceTypeDefaults.With(base.DeclaredDefaults, (nameof(RoslynWorkspaceConnectionConfiguration.ModeName), "Snapshot"));

    private IReadOnlyDictionary<string, object>? _declaredDefaults;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoslynWorkspaceConnectionType"/> class.
    /// </summary>
    public RoslynWorkspaceConnectionType() : base(
        name: "RoslynWorkspace",
        sectionName: "RoslynWorkspace",
        displayName: "Roslyn Workspace",
        description: "Roslyn MSBuildWorkspace for source code analysis and navigation",
        category: "Development", defaultContainerName: "RoslynWorkspaceConnectionConfiguration")
    {
        // The flat create request carried the solution path in BaseUrl and the mode in Protocol.
        EndpointAlias("baseUrl", nameof(RoslynWorkspaceConnectionConfiguration.SolutionPath));
        EndpointAlias("protocol", nameof(RoslynWorkspaceConnectionConfiguration.ModeName));

        // What a Roslyn workspace connection must state (its solution path and mode) is the configuration validator's; a create or
        // update that fails it is refused before it is saved (FDW-3541).
        EndpointValidation(new RoslynWorkspaceConnectionConfigurationValidator());

        Initialization((host, loggerFactory) =>
        {
            var services = host.Services;
            services.GetRequiredService<IConnectionConfigurationProvider>()
                .Register(
                    Name, services.GetRequiredService<IRoslynWorkspaceConnectionConfigurationProvider>());

            // The line above tells the connection domain how to READ this option's rows; this hands the
            // runtime connection provider what it BUILDS a workspace connection with. Without it
            // IConnectionProvider's registry has no entry for this option and every workspace
            // connection fails with "no factory for service option".
            var implementationRegistered = services.GetRequiredService<IConnectionProvider>()
                .Register(Name, () => services.GetRequiredService<IRoslynWorkspaceConnectionProvider>());
            if (!implementationRegistered.IsSuccess) return implementationRegistered.ToNewResult<IHost>();

            return GenericResult<IHost>.Success(host);
        });

        Configuration(builder =>
        {

    
                    return GenericResult<IHostApplicationBuilder>.Success(builder);
});

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddSingleton<IRoslynWorkspaceFactory, RoslynWorkspaceFactory>();
            builder.Services.TryAdd(new ServiceDescriptor(
                typeof(IRoslynWorkspaceConnectionFactory), typeof(RoslynWorkspaceConnectionFactory), ServiceLifetime.Singleton));
            builder.Services.TryAdd(new ServiceDescriptor(
                typeof(IRoslynWorkspaceConnectionProvider), typeof(RoslynWorkspaceConnectionProvider), ServiceLifetime.Singleton));
            builder.Services.AddSingleton<IRoslynWorkspaceConnectionConfigurationProvider, RoslynWorkspaceConnectionConfigurationProvider>(sp => new RoslynWorkspaceConnectionConfigurationProvider(sp.GetRequiredService<ILogger<RoslynWorkspaceConnectionConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), ConnectionTypes.ConfigurationConnection, PathName, Container));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

    }

    /// <summary>Phase 1: Register factory with main DI container.</summary>

    /// <summary>Phase 2: Resolve factory from DI and register with connection provider.</summary>

    /// <summary>Phase 3: Bind RoslynWorkspaceConnectionConfiguration from appsettings.</summary>

    /// <summary>
    /// RoslynWorkspace supports WorkspaceGraph and GetSymbolSource capabilities.
    /// </summary>
    public override IReadOnlyList<ICommandCapabilityType> SupportedCommands =>
    [
        CommandCapabilityTypes.ByName("WorkspaceGraph"),
        CommandCapabilityTypes.ByName("GetSymbolSource"),
    ];

    /// <inheritdoc/>
    protected override Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<RoslynWorkspaceConnectionConfiguration> EndpointAuthenticationDeclaration
        => Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<RoslynWorkspaceConnectionConfiguration>.None;

    /// <inheritdoc/>
    /// <remarks>A workspace connection opens a solution from the host's disk with the host process's own file-system access, so every such connection acts as the host.</remarks>
    protected override IGenericResult<bool> DecideHostIdentity(RoslynWorkspaceConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<bool>.Success(true);

    /// <inheritdoc/>
    /// <remarks>This kind calls no address that the platform administrator's list of allowed addresses governs: it opens what its configuration states (a server, a file, a path), not an http or https address.</remarks>
    protected override IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(RoslynWorkspaceConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([]);

    /// <inheritdoc/>
    /// <remarks>
    /// The provider of a workspace connection opens its solution through a workspace factory. A workspace factory states no setting and reads no secret, so one
    /// is made here, and a connection of this kind reads no secret from the managers it is handed.
    /// </remarks>
    protected override IGenericResult<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> BuildImplementationProvider(
        IRoslynWorkspaceConnectionFactory factory, ISecretManagerProvider secretManagers, ILoggerFactory? loggerFactory)
        => GenericResult<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>.Success(
            new RoslynWorkspaceConnectionProvider(
                factory,
                new RoslynWorkspaceFactory(loggerFactory?.CreateLogger<RoslynWorkspaceFactory>()),
                loggerFactory?.CreateLogger<RoslynWorkspaceConnectionProvider>()));

    /// <inheritdoc/>
    /// <remarks>A workspace connection opens files with the host process's own access; it carries no stored credential.</remarks>
    protected override IGenericResult<ConnectionCredentialSlots> DescribeCredentials(RoslynWorkspaceConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<ConnectionCredentialSlots>.Success(ConnectionCredentialSlots.None);

    /// <inheritdoc/>
    /// <remarks>A workspace connection carries no stored credential, so it reads no secret.</remarks>
    protected override IGenericResult<bool> DecideReadsStoredSecret(RoslynWorkspaceConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    protected override IGenericResult BindCredentialReferences(
        RoslynWorkspaceConnectionConfiguration configuration,
        string secretManagerName,
        IReadOnlyDictionary<string, string> secretKeyByField, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult.Failure(
            ConnectionsResultCodes.ByName("CredentialsUndetermined"),
            logger,
            ResultDetails.Create("name", configuration.Name, "reason", "this kind of connection carries no stored credential"));
}
