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

/// <summary>Removes a workspace template of the caller's tenant.</summary>
/// <remarks>A template belongs to the tenant the caller acts in; one saved while acting in the global tenant is shared by every tenant. Asks <c>workspace-templates:write</c>.</remarks>
public abstract class DeleteWorkspaceTemplateEndpointBase : Endpoint<WorkspaceTemplateNameRequest>
{
    private readonly IWorkspaceTemplates _templates;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DeleteWorkspaceTemplateEndpointBase"/> class.</summary>
    /// <param name="templates">Reads and saves the templates.</param>
    /// <param name="authentication">The caller, whose tenant the template belongs to.</param>
    /// <param name="logger">The logger.</param>
    protected DeleteWorkspaceTemplateEndpointBase(
        IWorkspaceTemplates templates,
        IAuthenticationContextAccessor authentication,
        ILogger<DeleteWorkspaceTemplateEndpointBase>? logger = null)
    {
        _templates = templates;
        _authentication = authentication;
        _logger = logger ?? NullLogger<DeleteWorkspaceTemplateEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspace-templates/{Name}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("workspace-templates:write");
#endif
        Summary(s =>
        {
            s.Summary = "Remove a workspace template";
            s.Description = "Removes one of the tenant's own templates. The workspaces made from it stay as they are.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceTemplateNameRequest req, CancellationToken ct)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId })
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceTemplateInvalid"), _logger, ResultDetails.Create("name", req.Name, "reason", "the caller is acting in no tenant")),
                HttpContext)).ConfigureAwait(false);
            return;
        }

        var removed = await _templates.Remove(tenantId, req.Name, ct).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
