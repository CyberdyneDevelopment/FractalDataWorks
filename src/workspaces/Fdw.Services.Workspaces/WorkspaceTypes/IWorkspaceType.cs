using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>A type of workspace: the options of <see cref="WorkspaceTypes"/>, each one an implementation a workspace's domain row names (FDW-9443).</summary>
/// <remarks>
/// A type states, with no default, whether a workspace of it holds development work and whether it accepts promotions (<see cref="IWorkspacePromotionShape"/>), and makes the
/// configuration record of its own kind. Nothing above this contract compares a type's name.
/// </remarks>
public interface IWorkspaceType : IServiceType, IWorkspacePromotionShape
{
    /// <summary>Makes a new, empty configuration record of this type, the one record a workspace of this type is saved as.</summary>
    /// <returns>A record whose members the caller sets before it saves it.</returns>
    IWorkspaceImplementationConfiguration NewConfiguration();

    /// <summary>Registers the provider of this type's configuration rows (the table the type declares).</summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="loggerFactory">The logger factory of the registration, when the host has one.</param>
    /// <returns>The builder, or the failure that stops the host.</returns>
    /// <remarks>Called by the collection's registration for every option, so no option sets a phase of its own (STC002).</remarks>
    IGenericResult<IHostApplicationBuilder> RegisterConfigurationProvider(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory);

    /// <summary>Attaches the provider of this type's rows to the workspace domain provider under the type's name.</summary>
    /// <param name="host">The started host.</param>
    /// <param name="loggerFactory">The logger factory of the initialization, when the host has one.</param>
    /// <returns>The host, or the failure that stops it: a missing domain provider or a refused attach.</returns>
    /// <remarks>Called by the collection's initialization for every option.</remarks>
    IGenericResult<IHost> AttachConfigurationProvider(IHost host, ILoggerFactory? loggerFactory);
}
