using System;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Abstractions;

/// <summary>
/// Where a document connection may reach (FDW-1498): the account, a container, or a folder within one, as the connection's root
/// path. Every path a command names is relative to it, and every resolved path is checked to lie inside it, in one place.
/// </summary>
public sealed class DocumentScope
{
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DocumentScope"/> class.</summary>
    /// <param name="root">The root path of the scope, within the account or container the connection reaches; the root is the whole of it.</param>
    /// <param name="logger">The logger the refusals of this scope are written to; a null logger writes nowhere.</param>
    public DocumentScope(DocumentPath root, ILogger? logger = null)
    {
        Root = root;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Gets the root path of the scope.</summary>
    public DocumentPath Root { get; }

    /// <summary>Resolves a path relative to the scope into the path the storage is asked for.</summary>
    /// <param name="relative">A path relative to the scope.</param>
    /// <returns>The path under the scope's root, or the failure when it lies outside the scope.</returns>
    [ReturnsResultCodes(20450)]
    public Result<DocumentPath> Resolve(DocumentPath relative) => Check(Root.Combine(relative), relative);

    /// <summary>Resolves text relative to the scope.</summary>
    /// <param name="relative">Text that is read as a path relative to the scope.</param>
    /// <returns>The resolved path, or the failure that names what is wrong with the text or that it lies outside the scope.</returns>
    [ReturnsResultCodeRange(20450, 20451)]
    public Result<DocumentPath> Resolve(string? relative)
    {
        var parsed = DocumentPath.Parse(relative, _logger);
        return !parsed.HasSucceeded(out var parsedValue) ? parsed : Resolve(parsedValue);
    }

    /// <summary>Says whether a path the storage reports lies inside the scope.</summary>
    /// <param name="resolved">A path under the account or container, as the storage names it.</param>
    /// <returns>True when it is the scope's root or below it.</returns>
    public bool Contains(DocumentPath resolved) => resolved.IsWithin(Root);

    /// <summary>Turns a path the storage reports back into one relative to the scope.</summary>
    /// <param name="resolved">A path under the scope's root.</param>
    /// <returns>The relative path, or the failure when the path is outside the scope.</returns>
    [ReturnsResultCodeRange(20450, 20451)]
    public Result<DocumentPath> Relative(DocumentPath resolved)
    {
        if (!Contains(resolved))
        {
            return Outside(resolved);
        }

        var below = Root.IsRoot ? resolved.Value : resolved.Value.Substring(Math.Min(resolved.Value.Length, Root.Value.Length + 1));
        return DocumentPath.Parse(below, _logger);
    }

    [ReturnsResultCodes(20450)]
    private Result<DocumentPath> Check(DocumentPath resolved, DocumentPath relative) =>
        Contains(resolved) ? Result<DocumentPath>.Succeeded(resolved) : Outside(relative);

    [ReturnsResultCodes(20450)]
    private Result<DocumentPath> Outside(DocumentPath path) =>
        Failure.From(DocumentResultCodes.ByName("DocumentOutsideScope"), _logger,
            ResultDetails.Create("Path", path.Value, "Scope", Root.Value));
}
