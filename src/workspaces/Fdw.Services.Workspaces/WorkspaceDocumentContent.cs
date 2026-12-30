using System;
using System.IO;
using Fdw.Documents.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace document's file read from its store (FDW-8981): the stream the caller disposes, and whether it is a range of the file.</summary>
public sealed class WorkspaceDocumentContent : IDisposable
{
    private readonly DocumentContent _content;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentContent"/> class.</summary>
    /// <param name="title">The document's title.</param>
    /// <param name="totalLength">The size of the whole file in bytes.</param>
    /// <param name="range">The range the stream holds; null when it holds the whole file.</param>
    /// <param name="content">What the store read.</param>
    public WorkspaceDocumentContent(string title, long totalLength, DocumentRange? range, DocumentContent content)
    {
        Title = title;
        TotalLength = totalLength;
        Range = range;
        _content = content;
    }

    /// <summary>Gets the document's title.</summary>
    public string Title { get; }

    /// <summary>Gets the size of the whole file in bytes.</summary>
    public long TotalLength { get; }

    /// <summary>Gets the range the stream holds; null when it holds the whole file (a store that does not read ranges answers the whole file).</summary>
    public DocumentRange? Range { get; }

    /// <summary>Gets the content type the store holds, or null when it holds none.</summary>
    public string? ContentType => _content.Info.ContentType;

    /// <summary>Gets the content, positioned at the start of the range or of the file.</summary>
    public Stream Content => _content.Content;

    /// <inheritdoc />
    public void Dispose() => _content.Dispose();
}
