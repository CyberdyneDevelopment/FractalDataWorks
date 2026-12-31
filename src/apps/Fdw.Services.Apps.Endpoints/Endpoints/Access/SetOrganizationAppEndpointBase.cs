using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Switches an app of its tenant on or off for an organization: <c>PATCH /organizations/{OrganizationId}/apps/{App}</c> (FDW-9997).</summary>
/// <remarks>Whether the caller may change that organization's list is decided by <see cref="IAppAccessProvider"/>. The switch is recorded in the administrative audit at the organization level.</remarks>
public abstract class SetOrganizationAppEndpointBase : Endpoint<SetOrganizationAppRequest, AppStateResponse>
{
    private readonly IAppAccessProvider _access;
    private readonly IAdministrativeAudit _audit;
    private readonly ILogger<SetOrganizationAppEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetOrganizationAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="access">Changes which apps an organization has.</param>
    /// <param name="audit">Records the change.</param>
    protected SetOrganizationAppEndpointBase(ILogger logger, IAppAccessProvider access, IAdministrativeAudit audit)
    {
        _logger = logger.ForOwner<SetOrganizationAppEndpointBase>();
        _access = access;
        _audit = audit;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string WritePolicy => "organizations:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/organizations/{OrganizationId}/apps/{App}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Switch an app on or off for an organization";
            s.Description = "Takes an app of its tenant away from an organization, or gives it back; the app is found by its name or its slug. An app the tenant does not have is refused. The caller must hold organizations:write for the organization. The switch is audited.";
        });
        Description(x => x.WithTags("organizations"));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SetOrganizationAppRequest req, CancellationToken ct)
    {
        if (req.Enabled is not { } enabled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AppEndpointLog<SetOrganizationAppEndpointBase>.EnabledRequired(_logger, req.App)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var set = await _access.SetForOrganization(req.OrganizationId, req.App, enabled, ct).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(set, HttpContext)).ConfigureAwait(false);
            return;
        }

        var itemId = string.Create(CultureInfo.InvariantCulture, $"{req.OrganizationId}:{setValue!.Name}");
        var audited = await AppAccessAudit.Record(_audit, enabled, AdministrativeLevels.ByName("Organization"), itemId, req.OrganizationId, ct).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            AppEndpointLog<SetOrganizationAppEndpointBase>.SwitchNotAudited(_logger, setValue.Name, itemId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(AppStateResponse.From(setValue), ct).ConfigureAwait(false);
    }
}
