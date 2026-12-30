using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Reads a workspace document's file (FDW-8981), streamed from the store; read standing is required. A single <c>Range: bytes=</c> is served as 206 when the store declares
/// ranged reads; otherwise the whole file is sent as 200.
/// </summary>
public abstract class GetWorkspaceDocumentContentEndpointBase : Endpoint<WorkspaceDocumentRouteRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="GetWorkspaceDocumentContentEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    protected GetWorkspaceDocumentContentEndpointBase(
        ILogger<GetWorkspaceDocumentContentEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access)
    {
        Logger = logger;
        _workspaces = workspaces;
        _access = access;
    }

    /// <summary>Gets the logger.</summary>
    protected new ILogger Logger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/workspaces/{Name}/documents/{Id}/content");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(summary =>
        {
            summary.Summary = "Read a workspace document's file";
            summary.Description = "Streams the file. Send one Range: bytes=first-last to read part of it; a store that cannot read a range sends the whole file.";
        });
        Description(description => description.WithTags("workspaces"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceDocumentRouteRequest req, CancellationToken ct)
    {
        var read = await Read(req, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var content) || content is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        using (content)
        {
            await Stream(content, ct).ConfigureAwait(false);
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDocumentContent>> Read(WorkspaceDocumentRouteRequest request, CancellationToken ct)
    {
        var workspace = await WorkspaceDocumentAccess.ToRead(_workspaces, _access, request.Name, Logger, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var readable) || readable is null)
            return workspace.PassUp<WorkspaceDocumentContent>();

        var range = await AskedRange(readable, request, ct).ConfigureAwait(false);
        return range.HasSucceeded(out var rangeValue)
            ? await Resolve<IWorkspaceDocuments>().Content(readable, request.Id, rangeValue, ct).ConfigureAwait(false)
            : range.PassUp<WorkspaceDocumentContent>();
    }

    // The range the caller asked for, or none. Only one range of bytes is served: a header of several, or of another unit, is refused rather than answered with the whole file.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DocumentRange?>> AskedRange(IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentRouteRequest request, CancellationToken ct)
    {
        if (!HttpContext.Request.Headers.TryGetValue(HeaderNames.Range, out var header) || header.Count == 0)
            return Result<DocumentRange?>.NoValue();

        if (!RangeHeaderValue.TryParse(header.ToString(), out var parsed)
            || !string.Equals(parsed.Unit.Value, "bytes", StringComparison.OrdinalIgnoreCase)
            || parsed.Ranges.Count != 1)
        {
            return Invalid(workspace.Name, "only one range of bytes can be read");
        }

        var item = parsed.Ranges.Single();
        if (item.From is { } from && item.To is { } to)
            return to >= from ? Result<DocumentRange?>.Succeeded(new DocumentRange(from, to - from + 1)) : Invalid(workspace.Name, "the range ends before it starts");

        return await OpenEnded(workspace, request, item, ct).ConfigureAwait(false);
    }

    // "bytes=first-" and "bytes=-count" need the file's size to become an offset and a length, and the size is known from the document's own listing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DocumentRange?>> OpenEnded(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentRouteRequest request, RangeItemHeaderValue item, CancellationToken ct)
    {
        var listed = await Resolve<IWorkspaceDocuments>().List([workspace], null, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var documents) || documents is null)
            return listed.PassUp<DocumentRange?>();

        var length = documents.Where(document => document.Id == request.Id).Select(document => (long?)document.Length).SingleOrDefault();
        if (length is not { } total)
        {
            // A document the workspace does not list is answered as the document layer answers one it has none of, whatever the range was.
            return Failure.From(
                    DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), Logger,
                    ResultDetails.Create("OrganizationId", workspace.OrganizationId, "Entity", "WorkspaceDocument", "Id", request.Id));
        }

        return WorkspaceDocumentRanges.OpenEnded(workspace.Name, item.From, item.To, total, Logger);
    }

    [ReturnsResultCodes(20051)]
    private Result<DocumentRange?> Invalid(string workspace, string reason) =>
        Failure.From(WorkspacesResultCodes.ByName("WorkspaceDocumentInvalid"), Logger, ResultDetails.Create("name", workspace, "reason", reason));

    private async Task Stream(WorkspaceDocumentContent content, CancellationToken ct)
    {
        var response = HttpContext.Response;
        if (content.Range is { } range)
        {
            response.StatusCode = StatusCodes.Status206PartialContent;
            response.Headers[HeaderNames.ContentRange] = string.Create(CultureInfo.InvariantCulture, $"bytes {range.Offset}-{range.Offset + range.Length - 1}/{content.TotalLength}");
            response.ContentLength = range.Length;
        }
        else
        {
            response.StatusCode = StatusCodes.Status200OK;
            response.ContentLength = content.TotalLength;
        }

        // A store that does not keep the content type leaves it unstated; none is made up, and the header is left off.
        if (content.ContentType is { Length: > 0 } contentType)
            response.ContentType = contentType;

        response.Headers[HeaderNames.ContentDisposition] = new ContentDispositionHeaderValue("attachment") { FileNameStar = content.Title }.ToString();
        await content.Content.CopyToAsync(response.Body, ct).ConfigureAwait(false);
    }
}
