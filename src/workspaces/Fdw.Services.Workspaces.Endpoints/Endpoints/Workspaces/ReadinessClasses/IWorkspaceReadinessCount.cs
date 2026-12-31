using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One count the readiness report makes of a workspace besides how far its data sets are bound, and where it puts the answer (FDW-8984).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceReadinessCount : ITypeOption<int, WorkspaceReadinessCountBase>
{
    /// <summary>Counts one thing of <paramref name="workspace"/> into the report.</summary>
    /// <param name="workspace">The workspace, which the caller has already checked the reader may view.</param>
    /// <param name="response">The report the count is written into.</param>
    /// <param name="services">Supplies the service the count reads through.</param>
    /// <param name="logger">Records the refusal.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure of the read the count makes, passed up as it was.</returns>
    Task<Result> Count(
        IWorkspaceImplementationConfiguration workspace, WorkspaceReadinessResponse response, IServiceProvider services, ILogger logger,
        CancellationToken cancellationToken = default);
}
