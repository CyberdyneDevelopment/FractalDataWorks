using Fdw.Services.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the configured WorkspaceTemplate members.</summary>
public interface IWorkspaceTemplateConfigurationProvider
    : IDomainConfigurationProvider<IWorkspaceTemplateImplementationConfiguration>
{
}
