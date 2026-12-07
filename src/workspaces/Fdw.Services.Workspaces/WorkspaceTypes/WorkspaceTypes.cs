using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The types of workspace: <c>DataWorkspace</c>, the main workspace, and <c>DataDevelopmentWorkspace</c>, where data work is developed before it is finished (FDW-9443).
/// </summary>
/// <remarks>
/// <para>
/// A workspace is shaped like a connection. The domain row (<c>workspace.Workspace</c>) says which type a workspace is, in its <c>Implementation</c>; the implementation row, in the table
/// that type declares, holds every field the workspace needs. A type added later is one more option of this collection: it brings its own record, and its own table where its
/// fields differ.
/// </para>
/// <para>
/// This collection registers the workspace domain provider and attaches each type's provider to it, in the framework's three phases; nothing is registered by a host.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(WorkspaceTypeBase),
    typeof(IWorkspaceType),
    typeof(WorkspaceTypes),
    ServiceCategory = "Workspace",
    RestrictToCurrentCompilation = true)]
public partial class WorkspaceTypes : ServiceTypeCollectionBase<WorkspaceTypeBase, IWorkspaceType>
{
    /// <summary>The connection this domain's configuration rows are read from and written to.</summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    static WorkspaceTypes()
    {
        // The domain provider this collection builds, built at start so a refused attach of a type stops the host (FDW-8314).
        AttachesAtStart<WorkspaceConfigurationProvider>();

        var collectOptions = RegisterFunc;
        var initializeOptions = InitializationFunc;

        // The workspace provider writes each workspace's description with the descriptions writer, in the unit of the write (FDW-6208): a host that registered this
        // collection without the Descriptions service type is refused at Initialize with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(WorkspaceRegistrationLog.DescriptionWriterNotRegistered);

        // The workspace list searches the descriptions and reads each workspace's own in its one query (FDW-8146): a store that holds workspaces and declares no
        // descriptions is refused here, not at the first list. So is one whose type tables, searched by display name and purpose, cannot be joined by their declared key (FDW-8168).
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (initialized.IsFailure)
                return initialized;

            // Each type's provider is attached to the domain provider here, once for every option (STC002: no option sets a phase of its own); a refused attach stops the host.
            foreach (var type in Options.OfType<IWorkspaceType>())
            {
                var attached = type.AttachConfigurationProvider(host, loggerFactory);
                if (attached.IsFailure)
                    return attached;
            }

            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(ConfigurationConnection, "Workspace");
            if (declared.IsFailure)
                return declared.ToNewResult<IHost>();

            var joined = host.Services.GetRequiredService<WorkspaceConfigurationProvider>().ImplementationSearchesDeclared();
            return joined.IsFailure ? joined.ToNewResult<IHost>() : GenericResult<IHost>.Success(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<WorkspaceTypes>() ?? NullLogger<WorkspaceTypes>.Instance;

            var collected = collectOptions(builder, loggerFactory);
            if (collected.IsFailure)
                return collected;

            // Each type's provider is registered here, once for every option (STC002: no option sets a phase of its own).
            foreach (var type in Options.OfType<IWorkspaceType>())
            {
                var registered = type.RegisterConfigurationProvider(builder, loggerFactory);
                if (registered.IsFailure)
                    return registered;
            }

            // The concrete type is registered as well as the interface, and the interface resolves to it, so both are one instance: the endpoints take the interface and
            // the options attach to it.
            builder.Services.TryAddSingleton<WorkspaceConfigurationProvider>(sp => new WorkspaceConfigurationProvider(
                sp.GetRequiredService<ILogger<WorkspaceConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                ConfigurationConnection, "workspace", "Workspace",
                sp.GetRequiredService<IDescriptionWriter>(),
                sp.GetRequiredService<IDescriptionQueries>()));
            builder.Services.TryAddSingleton<IWorkspaceConfigurationProvider>(sp => sp.GetRequiredService<WorkspaceConfigurationProvider>());

            // A cited domain (FDW-8979): a document link names a workspace's durable id, and the link target check asks this provider whether it is current. One line per cited
            // domain, in the two-type form TryAddEnumerable needs; the factory hands out the one provider instance the rest of the host reads through.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDomainConfigurationProvider, WorkspaceConfigurationProvider>(sp => sp.GetRequiredService<WorkspaceConfigurationProvider>()));
            builder.Services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();

            WorkspaceTypesLog.DomainProviderRegistered(log, Options.Length);
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
    }
}
