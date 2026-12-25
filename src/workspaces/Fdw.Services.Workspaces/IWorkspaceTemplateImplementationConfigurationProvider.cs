using Fdw.Services.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the workspace template implementation's own configuration to the domain that registers it.</summary>
public interface IWorkspaceTemplateImplementationConfigurationProvider
    : IImplementationConfigurationProvider<IWorkspaceTemplateImplementationConfiguration>
{
}
