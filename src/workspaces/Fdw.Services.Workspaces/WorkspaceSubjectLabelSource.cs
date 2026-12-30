using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The label of a note whose subject is a workspace: the workspace's name (FDW-8978).</summary>
/// <remarks>The workspace is this package's own kind, so this package registers its source; the other kinds are stated by the packages that own them.</remarks>
public sealed class WorkspaceSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly ILogger<WorkspaceSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabelSource"/> class.</summary>
    /// <param name="workspaces">Reads the workspaces.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceSubjectLabelSource(IWorkspaceConfigurationProvider workspaces, ILogger<WorkspaceSubjectLabelSource>? logger = null)
    {
        _workspaces = workspaces;
        _logger = logger ?? NullLogger<WorkspaceSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => WorkspaceNoteSubjects.WorkspaceKind;

    /// <inheritdoc />
    /// <remarks>A workspace that was retired (<c>IsDeleted</c>) has no label, as a data set that was retired has none: a retired subject is not current.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _workspaces.Get(subjectIds, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        // A read that succeeds with no list is a fault of the provider, reported as the notes route reports it: never answered as "no workspace has a label".
        if (readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(workspace => !workspace.IsDeleted
 && workspace.Name.Length > 0).ToDictionary(workspace => workspace.Id, workspace => workspace.Name));
    }
}
