using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Adds a document to a workspace (FDW-8981): a multipart form of a title, an optional subject and exactly one file; write standing is required.
/// </summary>
/// <remarks>
/// The route holds no business logic: it checks the request is a document, finds the workspace and asks <see cref="IWorkspaceAccessPolicy"/>, then hands the file's stream to
/// <see cref="IWorkspaceDocuments.Upload"/>. The largest file is the option's <c>DocumentMaxBytes</c>; the host's own request limits (Kestrel, form) apply as well and are the
/// host's configuration.
/// </remarks>
public abstract class UploadWorkspaceDocumentEndpointBase : Endpoint<UploadWorkspaceDocumentRequest, WorkspaceDocumentResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="UploadWorkspaceDocumentEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    protected UploadWorkspaceDocumentEndpointBase(
        ILogger<UploadWorkspaceDocumentEndpointBase> logger,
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
        Post("/workspaces/{Name}/documents");
        AllowFileUploads();
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(summary =>
        {
            summary.Summary = "Add a document to a workspace";
            summary.Description = "A multipart form with a title, optionally subjectKind and subjectId (sent together), and exactly one file. Returns the document.";
        });
        Description(description => description.WithTags("workspaces"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(UploadWorkspaceDocumentRequest req, CancellationToken ct)
    {
        var upload = await Upload(req, ct).ConfigureAwait(false);
        if (!upload.HasSucceeded(out var uploadValue) || uploadValue is not { } item)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(upload, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResultAsync(TypedResults.Json(WorkspaceDocumentResponse.From(item), statusCode: StatusCodes.Status201Created)).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDocumentItem>> Upload(UploadWorkspaceDocumentRequest request, CancellationToken ct)
    {
        var workspace = await WorkspaceDocumentAccess.ToAdd(_workspaces, _access, request.Name, Logger, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue) || workspaceValue is not { } writable)
            return workspace.PassUp<WorkspaceDocumentItem>();

        var reason = Refusal(request);
        if (reason is not null)
        {
            return Failure.From(
                    WorkspacesResultCodes.ByName("WorkspaceDocumentInvalid"), Logger,
                    ResultDetails.Create("name", request.Name, "reason", reason));
        }

        var file = HttpContext.Request.Form.Files[0];
        var subject = request.SubjectId is { } id && request.SubjectKind is { } kind ? new WorkspaceDocumentSubject(kind, id) : null;
        await using var content = file.OpenReadStream();
        return await Resolve<IWorkspaceDocuments>()
            .Upload(writable, new WorkspaceDocumentUpload(request.Title, file.ContentType, file.Length, content, subject), ct)
            .ConfigureAwait(false);
    }

    // What is wrong with the request, in words; null when it is a document. Nothing is assumed in the place of a part that is missing: no title is taken from the file's name.
    private string? Refusal(UploadWorkspaceDocumentRequest request) =>
        HttpContext.Request.Form.Files.Count != 1
            ? "exactly one file is required"
            : string.IsNullOrWhiteSpace(HttpContext.Request.Form.Files[0].ContentType)
                ? "the file states no content type"
                : string.IsNullOrWhiteSpace(request.Title)
                    ? "the document has no title"
                    : string.IsNullOrWhiteSpace(request.SubjectKind) != (request.SubjectId is null)
                        ? "subjectKind and subjectId are sent together or not at all"
                        : null;
}
