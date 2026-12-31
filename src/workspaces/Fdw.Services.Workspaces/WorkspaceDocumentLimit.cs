using Fdw.Documents.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Judges a file's size against the limit the workspace document settings state (FDW-8981); the limit is configuration, and 0 states none.</summary>
internal static class WorkspaceDocumentLimit
{
    /// <summary>Judges a size.</summary>
    /// <param name="settings">The settings, which state the limit.</param>
    /// <param name="length">The size in bytes.</param>
    /// <param name="path">Where the file is or would be, named in the refusal.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the document layer's own <c>DocumentTooLarge</c> when a limit is stated and the size is over it.</returns>
    [ReturnsResultCodes(20452)]
    public static Result Check(WorkspaceDocumentSettings settings, long length, string path, ILogger logger) =>
        settings.HasSizeLimit && length > settings.DocumentMaxBytes
            ? Failure.From(
                DocumentResultCodes.ByName("DocumentTooLarge"), logger,
                ResultDetails.Create("Path", path, "Length", length, "Limit", settings.DocumentMaxBytes))
            : Result.Succeeded();
}
