using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>The label of a workspace resource or a note whose subject is a pipeline: the pipeline's name (FDW-11242).</summary>
public sealed class PipelineSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDomainRecordProvider<DomainConfiguration>> _pipelines;
    private readonly ILogger<PipelineSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineSubjectLabelSource"/> class.</summary>
    /// <param name="pipelines">Gives the provider that reads the pipelines, asked for at the first read.</param>
    /// <param name="logger">The logger.</param>
    public PipelineSubjectLabelSource(Func<IDomainRecordProvider<DomainConfiguration>> pipelines, ILogger<PipelineSubjectLabelSource>? logger = null)
    {
        _pipelines = pipelines;
        _logger = logger ?? NullLogger<PipelineSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => PipelineItemType.KindName;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines().Get(subjectIds, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        if (readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(member => member.Name.Length > 0).ToDictionary(member => member.Id, member => member.Name));
    }
}
