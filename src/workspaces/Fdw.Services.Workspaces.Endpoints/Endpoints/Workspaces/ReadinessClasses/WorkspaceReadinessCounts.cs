using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The counts the readiness report makes of a workspace besides the binding scale: its open questions and its documents (FDW-8984).</summary>
/// <remarks>The report counts through every option the collection holds, one class each, so a further count is a further class and no switch changes.</remarks>
[TypeCollection(typeof(WorkspaceReadinessCountBase), typeof(IWorkspaceReadinessCount), typeof(WorkspaceReadinessCounts))]
[ExcludeFromCodeCoverage]
public abstract partial class WorkspaceReadinessCounts : TypeCollectionBase<WorkspaceReadinessCountBase, IWorkspaceReadinessCount>
{
    // The generated NotFound sentinel counts nothing: the report has no count of that name, which is the platform's own fault.
    private sealed partial class NotFoundWorkspaceReadinessCounts
    {
        /// <inheritdoc />
        [ReturnsResultCodes(90026)]
        public override Task<Result> Count(
            IWorkspaceImplementationConfiguration workspace, WorkspaceReadinessResponse response, IServiceProvider services, ILogger logger,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Result>(Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceReadinessCountUnknown"), logger, ResultDetails.Create("workspace", workspace.Name)));
    }
}
