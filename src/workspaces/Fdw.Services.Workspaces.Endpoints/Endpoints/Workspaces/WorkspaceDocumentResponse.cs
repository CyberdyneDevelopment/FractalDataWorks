using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One document of a workspace (FDW-8981).</summary>
public class WorkspaceDocumentResponse
{
    /// <summary>Gets or sets the document's public id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the title the uploader gave it.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the size of the file in bytes.</summary>
    public long Length { get; set; }

    /// <summary>Gets or sets the hash of the file's content, as the algorithm, a colon and the hex digits.</summary>
    public string ContentHash { get; set; } = string.Empty;

    /// <summary>Gets or sets when it was uploaded.</summary>
    public DateTimeOffset UploadedAt { get; set; }

    /// <summary>Gets or sets the durable id of the workspace it belongs to.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>Gets or sets the name of the workspace it belongs to.</summary>
    public string WorkspaceName { get; set; } = string.Empty;

    /// <summary>Gets or sets what it is about; none when it is only the workspace's.</summary>
    public IList<WorkspaceDocumentSubjectDto> Subjects { get; set; } = [];

    /// <summary>Projects the service's item to the response.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The response.</returns>
    public static WorkspaceDocumentResponse From(WorkspaceDocumentItem item) =>
        new()
        {
            Id = item.Id,
            Title = item.Title,
            Length = item.Length,
            ContentHash = item.ContentHash,
            UploadedAt = item.UploadedAt,
            WorkspaceId = item.WorkspaceId,
            WorkspaceName = item.WorkspaceName,
            Subjects = [.. item.Subjects.Select(subject => new WorkspaceDocumentSubjectDto { Kind = subject.Kind, Id = subject.Id })],
        };
}
