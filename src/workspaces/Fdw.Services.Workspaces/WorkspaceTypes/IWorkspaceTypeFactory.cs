using Fdw.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The factory contract of a workspace type: it makes no service of its own; a workspace type only states what a workspace of that type is and registers the provider of its configuration (FDW-9443).</summary>
public interface IWorkspaceTypeFactory : IServiceFactory<IGenericService, IServiceConfiguration>
{
}
