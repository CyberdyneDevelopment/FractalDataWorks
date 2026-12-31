using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Adds a workspace template to the caller's tenant, or changes one it has.</summary>
/// <remarks>A template belongs to the tenant the caller acts in; one saved while acting in the global tenant is shared by every tenant. Asks <c>workspace-templates:write</c>.</remarks>
public abstract class SaveWorkspaceTemplateEndpointBase : Endpoint<SaveWorkspaceTemplateRequest, WorkspaceTemplateDto>
{
    private readonly IWorkspaceTemplates _templates;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="SaveWorkspaceTemplateEndpointBase"/> class.</summary>
    /// <param name="templates">Reads and saves the templates.</param>
    /// <param name="authentication">The caller, whose tenant the template belongs to.</param>
    /// <param name="logger">The logger.</param>
    protected SaveWorkspaceTemplateEndpointBase(
        IWorkspaceTemplates templates,
        IAuthenticationContextAccessor authentication,
        ILogger<SaveWorkspaceTemplateEndpointBase>? logger = null)
    {
        _templates = templates;
        _authentication = authentication;
        _logger = logger ?? NullLogger<SaveWorkspaceTemplateEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/workspace-templates");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("workspace-templates:write");
#endif
        Summary(s =>
        {
            s.Summary = "Save a workspace template";
            s.Description = "Adds a template to the tenant, or changes the one of that name to what is stated. Workspaces made from it before stay as they are.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SaveWorkspaceTemplateRequest req, CancellationToken ct)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId })
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                Failure.From(WorkspacesResultCodes.ByName("WorkspaceTemplateInvalid"), _logger, ResultDetails.Create("name", req.Name, "reason", "the caller is acting in no tenant")),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        var saved = await _templates.Save(tenantId, WorkspaceTemplateMapper.Stated(req), ct).ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue) || savedValue is not { } template)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(saved, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(WorkspaceTemplateMapper.From(template, tenantId), ct).ConfigureAwait(false);
    }
}
