using System.Diagnostics.CodeAnalysis;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace type whose configuration is one record type: registers the provider of that record and attaches it to the workspace domain provider (FDW-9443).</summary>
/// <typeparam name="TConfiguration">The configuration record of a workspace of this type.</typeparam>
/// <remarks>
/// The shared body of every option of <see cref="WorkspaceTypes"/>, so that a type states only what makes it different: its name, its table and the two properties of its
/// promotion shape. <see cref="RegisterConfigurationProvider"/> adds the provider of the type's table and <see cref="AttachConfigurationProvider"/> attaches it to the domain provider
/// under the type's name, where a refusal of the attach is returned and stops the host; the collection calls both for every option, so no option sets a phase func of its own.
/// </remarks>
[ExcludeFromCodeCoverage]
public abstract class WorkspaceType<TConfiguration> : WorkspaceTypeBase
    where TConfiguration : WorkspaceConfigurationBase, IWorkspaceImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceType{TConfiguration}"/> class.</summary>
    /// <param name="name">The type's name.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="description">What a workspace of this type is.</param>
    /// <param name="defaultContainerName">The table this type's rows live in.</param>
    /// <param name="holdsDevelopmentWork">Whether a workspace of this type holds work in development.</param>
    /// <param name="acceptsPromotions">Whether a workspace of this type accepts things promoted into it.</param>
    protected WorkspaceType(string name, string displayName, string description, string defaultContainerName, bool holdsDevelopmentWork, bool acceptsPromotions)
        : base(name, displayName, description, defaultContainerName, holdsDevelopmentWork, acceptsPromotions)
    {
    }

    /// <inheritdoc />
    public override IGenericResult<IHostApplicationBuilder> RegisterConfigurationProvider(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var log = loggerFactory?.CreateLogger<WorkspaceType<TConfiguration>>() ?? NullLogger<WorkspaceType<TConfiguration>>.Instance;
        WorkspaceTypesLog.TypeRegistering(log, Name, Container, HoldsDevelopmentWork, AcceptsPromotions);

        builder.Services.TryAddSingleton<WorkspaceImplementationConfigurationProvider<TConfiguration>>(sp =>
            new WorkspaceImplementationConfigurationProvider<TConfiguration>(
                sp.GetRequiredService<ILogger<WorkspaceImplementationConfigurationProvider<TConfiguration>>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                WorkspaceTypes.ConfigurationConnection, PathName, Container));
        WorkspaceTypesLog.ProviderRegistered(log, Name, nameof(WorkspaceImplementationConfigurationProvider<TConfiguration>));

        return GenericResult<IHostApplicationBuilder>.Success(builder);
    }

    /// <inheritdoc />
    public override IGenericResult<IHost> AttachConfigurationProvider(IHost host, ILoggerFactory? loggerFactory)
    {
        var log = loggerFactory?.CreateLogger<WorkspaceType<TConfiguration>>() ?? NullLogger<WorkspaceType<TConfiguration>>.Instance;
        if (host.Services.GetService<IWorkspaceConfigurationProvider>() is not { } domain)
            return GenericResult<IHost>.Failure(WorkspaceTypesLog.DomainProviderMissing(log, Name));

        var attached = domain.Register(Name, host.Services.GetRequiredService<WorkspaceImplementationConfigurationProvider<TConfiguration>>());
        if (attached.IsFailure)
            return attached.ToNewResult<IHost>();

        WorkspaceTypesLog.TypeAttached(log, Name, Container);
        return GenericResult<IHost>.Success(host);
    }

    /// <inheritdoc />
    public override IWorkspaceImplementationConfiguration NewConfiguration() => new TConfiguration();
}
