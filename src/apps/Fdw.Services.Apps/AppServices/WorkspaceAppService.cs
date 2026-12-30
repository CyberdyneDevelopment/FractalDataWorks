using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Workspaces, where data work is developed and kept.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class WorkspaceAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Workspace";

    /// <summary>Initializes a new instance of the <see cref="WorkspaceAppService"/> class.</summary>
    public WorkspaceAppService()
        : base(ServiceName)
    {
    }
}
