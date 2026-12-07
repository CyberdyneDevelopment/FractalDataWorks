using System;
using Fdw.Documents.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Turns a range of bytes that states only one end into the offset and length the document store reads (FDW-8981).</summary>
public static class WorkspaceDocumentRanges
{
    /// <summary>Resolves <c>bytes=first-</c> (a start) or <c>bytes=-count</c> (the last bytes) against the size of a file.</summary>
    /// <param name="workspaceName">The workspace, for the failure's details.</param>
    /// <param name="first">The first byte asked for, or null when the range counts from the end.</param>
    /// <param name="count">How many of the last bytes are asked for, or null when the range states a start.</param>
    /// <param name="total">The file's size in bytes.</param>
    /// <param name="logger">The logger the failure is written to.</param>
    /// <returns>The offset and length, or a failure coded <c>WorkspaceDocumentInvalid</c> when the range states neither a start nor a count, or starts at or past the end of the file.</returns>
    public static IGenericResult<DocumentRange?> OpenEnded(string workspaceName, long? first, long? count, long total, ILogger logger)
    {
        long offset;
        if (first is { } start)
            offset = start;
        else if (count is { } last)
            offset = Math.Max(0L, total - last);
        else
            return Invalid(workspaceName, "the range names neither a start nor a length", logger);

        return offset < total && offset >= 0
            ? GenericResult<DocumentRange?>.Success(new DocumentRange(offset, total - offset))
            : Invalid(workspaceName, "the range starts past the end of the file", logger);
    }

    private static IGenericResult<DocumentRange?> Invalid(string workspaceName, string reason, ILogger logger) =>
        GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceDocumentInvalid"), logger, ResultDetails.Create("name", workspaceName, "reason", reason))
            .ToNewResult<DocumentRange?>();
}
