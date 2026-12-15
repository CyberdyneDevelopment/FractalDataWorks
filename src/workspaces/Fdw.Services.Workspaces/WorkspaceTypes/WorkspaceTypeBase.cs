using Fdw.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Base of the workspace types: the options of <see cref="WorkspaceTypes"/> (FDW-9443).</summary>
/// <remarks>
/// <para>
/// A workspace is shaped like a connection: a domain row (<c>workspace.Workspace</c>) whose <c>Implementation</c> names the type, and one implementation row, in the table that
/// type declares, that holds every field the workspace needs. Every type closes the base on the one factory interface of the domain, as the other domains' bases do.
/// </para>
/// <para>
/// Each type states, in its constructor and with no default, whether a workspace of it holds development work and whether it accepts promotions. A promotion is decided
/// by those two properties, never by comparing the name of a type.
/// </para>
/// </remarks>
public abstract class WorkspaceTypeBase
    : ServiceTypeBase<IGenericService, IWorkspaceTypeFactory, IServiceConfiguration>,
      IWorkspaceType
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTypeBase"/> class.</summary>
    /// <param name="name">The type's name: the <c>Implementation</c> of the domain row of a workspace of this type.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="description">What a workspace of this type is.</param>
    /// <param name="defaultContainerName">The table this type's implementation rows live in: {Type}Configuration. Required, so every type states it; its registration reads it back as Container.</param>
    /// <param name="holdsDevelopmentWork">Whether a workspace of this type holds work in development.</param>
    /// <param name="acceptsPromotions">Whether a workspace of this type accepts things promoted into it.</param>
    protected WorkspaceTypeBase(
        string name, string displayName, string description, string defaultContainerName, bool holdsDevelopmentWork, bool acceptsPromotions)
        : base(name,
               "WorkspaceTypes",
               displayName,
               description,
               category: "Workspace",
               defaultDataStoreName: () => PlatformConnection.Name,
               defaultPathName: "workspace",
               defaultContainerName: defaultContainerName)
    {
        HoldsDevelopmentWork = holdsDevelopmentWork;
        AcceptsPromotions = acceptsPromotions;
    }

    /// <inheritdoc />
    public bool HoldsDevelopmentWork { get; }

    /// <inheritdoc />
    public bool AcceptsPromotions { get; }

    /// <inheritdoc />
    public bool MayPromoteInto(IWorkspacePromotionShape target) => HoldsDevelopmentWork && target.AcceptsPromotions;

    /// <inheritdoc />
    public abstract IWorkspaceImplementationConfiguration NewConfiguration();

    /// <inheritdoc />
    public abstract IGenericResult<IHostApplicationBuilder> RegisterConfigurationProvider(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory);

    /// <inheritdoc />
    public abstract IGenericResult<IHost> AttachConfigurationProvider(IHost host, ILoggerFactory? loggerFactory);
}
