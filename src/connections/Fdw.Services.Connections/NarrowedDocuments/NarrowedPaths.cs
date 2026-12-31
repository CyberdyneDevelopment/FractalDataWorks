using System;
using System.Collections.Generic;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Abstractions.Commands;
using Fdw.Results;

namespace Fdw.Services.Connections.NarrowedDocuments;

/// <summary>Places the paths of a command under a folder, and makes the paths of a result relative to it again.</summary>
internal static class NarrowedPaths
{
    [ReturnsResultCodes(20450, 91010)]
    internal static Result<IDocumentCommand> Below(DocumentScope folder, DocumentPath path, Func<DocumentPath, IDocumentCommand> build)
    {
        var resolved = folder.Resolve(path);
        return !resolved.HasSucceeded(out var resolvedValue) ? resolved.PassUp<IDocumentCommand>() : Result<IDocumentCommand>.Succeeded(build(resolvedValue));
    }

    [ReturnsResultCodes(20450, 91010)]
    internal static Result<IDocumentCommand> BelowBoth(
        DocumentScope folder, DocumentPath first, DocumentPath second, Func<DocumentPath, DocumentPath, IDocumentCommand> build)
    {
        var one = folder.Resolve(first);
        var other = folder.Resolve(second);
        if (!one.HasSucceeded(out var oneValue))
        {
            return one.PassUp<IDocumentCommand>();
        }

        return !other.HasSucceeded(out var otherValue) ? other.PassUp<IDocumentCommand>() : Result<IDocumentCommand>.Succeeded(build(oneValue, otherValue));
    }

    [ReturnsResultCodeRange(20450, 20451)]
    [ReturnsResultCodes(91010)]
    internal static Result<DocumentInfo> RelativeInfo(DocumentScope folder, DocumentInfo info)
    {
        var relative = folder.Relative(info.Path);
        return !relative.HasSucceeded(out var relativeValue)
            ? relative.PassUp<DocumentInfo>()
            : Result<DocumentInfo>.Succeeded(new DocumentInfo(
                relativeValue, info.Length, info.ContentType, info.LastModified, info.ContentHash, info.Version, info.Metadata));
    }

    [ReturnsResultCodeRange(20450, 20451)]
    [ReturnsResultCodes(91010)]
    internal static Result<DocumentPage> RelativePage(DocumentScope folder, DocumentPage page)
    {
        var items = new List<DocumentInfo>(page.Items.Count);
        foreach (var item in page.Items)
        {
            var relative = RelativeInfo(folder, item);
            if (!relative.HasSucceeded(out var relativeValue) || relativeValue is null)
            {
                return relative.PassUp<DocumentPage>();
            }

            items.Add(relativeValue);
        }

        return Result<DocumentPage>.Succeeded(new DocumentPage(items, page.Continuation));
    }

    [ReturnsResultCodeRange(20450, 20451)]
    [ReturnsResultCodes(91010)]
    internal static Result<DocumentContent> RelativeContent(DocumentScope folder, DocumentContent content)
    {
        var relative = RelativeInfo(folder, content.Info);
        if (!relative.HasSucceeded(out var relativeValue) || relativeValue is null)
        {
            content.Dispose();
            return relative.PassUp<DocumentContent>();
        }

        return Result<DocumentContent>.Succeeded(new DocumentContent(relativeValue, content.Content));
    }
}
