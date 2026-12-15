using System.IO;

namespace Fdw.Services.Workspaces;

/// <summary>A file to add to a workspace (FDW-8981): its title, the content as a stream, how large it says it is and, when stated, what it is about.</summary>
/// <param name="Title">The document's title.</param>
/// <param name="ContentType">The content type to keep with the file; null states none.</param>
/// <param name="Length">The size the caller says the content has, in bytes; judged against the size limit before anything is written.</param>
/// <param name="Content">The content, read from its current position and never held whole. Once the file store is asked to store it, the upload disposes it, so the caller does not read it afterwards; a refusal before that leaves it open.</param>
/// <param name="Subject">What the document is about; null states none.</param>
public sealed record WorkspaceDocumentUpload(string Title, string? ContentType, long Length, Stream Content, WorkspaceDocumentSubject? Subject);
