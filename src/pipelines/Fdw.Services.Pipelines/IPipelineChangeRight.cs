using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Services.Pipelines;

/// <summary>The right to make and change pipelines, judged in the workspaces that own them (FDW-11040).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineChangeRight
{
    /// <summary>Judges whether the caller may make a pipeline in the default workspace.</summary>
    /// <param name="placement">The placement of pipelines.</param>
    /// <param name="request">The pipeline to be made.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why not.</returns>
    Task<Result> MayCreate(IConfigurationPlacement placement, PlacementRequest request, CancellationToken cancellationToken = default);

    /// <summary>Judges whether the caller may change or delete a pipeline, or a part of it.</summary>
    /// <param name="pipelineId">The pipeline's durable id.</param>
    /// <param name="name">The pipeline's name.</param>
    /// <param name="implementations">The implementation it has and, on a save, the one it is to have.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why not.</returns>
    Task<Result> MayChange(Guid pipelineId, string name, IReadOnlyCollection<string?> implementations, CancellationToken cancellationToken = default);

    /// <summary>Whether the caller manages pipelines in a workspace that owns a resource.</summary>
    /// <param name="resourceKind">The kind of resource.</param>
    /// <param name="resourceId">The resource.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Whether the caller manages one, or why it could not be told.</returns>
    Task<Result<bool>> ManagesOwnerOf(string resourceKind, Guid resourceId, CancellationToken cancellationToken = default);
}
