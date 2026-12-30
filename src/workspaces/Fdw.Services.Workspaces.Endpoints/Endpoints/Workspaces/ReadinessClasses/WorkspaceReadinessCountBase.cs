using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The base of every count the readiness report makes of a workspace besides the binding scale (FDW-8984).</summary>
[ExcludeFromCodeCoverage]
public abstract class WorkspaceReadinessCountBase : TypeOptionBase<WorkspaceReadinessCountBase>, IWorkspaceReadinessCount
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceReadinessCountBase"/> class.</summary>
    /// <param name="name">The count's name, which the report's field is named for.</param>
    protected WorkspaceReadinessCountBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Count(
        IWorkspaceImplementationConfiguration workspace, WorkspaceReadinessResponse response, IServiceProvider services, ILogger logger,
        CancellationToken cancellationToken = default);
}
