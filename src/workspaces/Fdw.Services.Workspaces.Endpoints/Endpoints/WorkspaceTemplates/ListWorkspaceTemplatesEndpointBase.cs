using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists the templates the caller's tenant makes workspaces from: its own and those every tenant shares.</summary>
/// <remarks>Everyone signed in may ask: whoever may make a workspace picks a template. A caller acting in no tenant has none.</remarks>
public abstract class ListWorkspaceTemplatesEndpointBase : CrudListEndpointBase<WorkspaceTemplateDto>
{
    private readonly IWorkspaceTemplates _templates;
    private readonly IAuthenticationContextAccessor _authentication;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceTemplatesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="templates">Reads the templates.</param>
    /// <param name="authentication">The caller.</param>
    protected ListWorkspaceTemplatesEndpointBase(
        ILogger<ListWorkspaceTemplatesEndpointBase> logger, IWorkspaceTemplates templates, IAuthenticationContextAccessor authentication) : base(logger)
    {
        _templates = templates;
        _authentication = authentication;
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspace-templates";

    /// <inheritdoc />
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    /// <remarks>Off: the answer depends on the caller's tenant, and a tag names only the container.</remarks>
    protected override bool ETagEnabled => false;

    /// <inheritdoc />
    protected override string EndpointSummary => "List the workspace templates";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns the templates of the caller's tenant and those every tenant shares, with what a workspace made from each may hold and its roles.";

    /// <inheritdoc />
    protected override async Task<IGenericResult<List<WorkspaceTemplateDto>>> LoadItems(CancellationToken ct)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId }) return GenericResult<List<WorkspaceTemplateDto>>.Success([]);

        var read = await _templates.Of(tenantId, ct).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } templates
            ? read.ToNewResult<List<WorkspaceTemplateDto>>()
            : GenericResult<List<WorkspaceTemplateDto>>.Success([.. templates.Select(template => WorkspaceTemplateMapper.From(template, tenantId))]);
    }
}
