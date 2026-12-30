using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the apps one thing of a domain is in: <c>GET /{ResourceName}/{Name}/apps</c> (FDW-10001).</summary>
/// <typeparam name="TConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// The same route serves every domain whose provider is an <see cref="IAppLinkedConfigurationProvider{TImplementationConfiguration}"/>; a host binds it once for each. The thing is read
/// as the caller, so one they cannot see is not found, and the apps are those of the tenant the caller acts in.
/// </remarks>
public abstract class ListMemberAppsEndpointBase<TConfiguration> : Endpoint<MemberAppsRequest, List<MemberAppResponse>>
    where TConfiguration : IImplementationConfiguration
{
    private readonly IDomainConfigurationProvider<TConfiguration> _members;
    private readonly IAppLinkedConfigurationProvider<TConfiguration> _links;
    private readonly ILogger<ListMemberAppsEndpointBase<TConfiguration>> _logger;

    /// <summary>Initializes a new instance of the <see cref="ListMemberAppsEndpointBase{TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="members">Reads the thing: the provider of its domain.</param>
    /// <param name="links">Holds the thing's app links: the same provider, whose members can be put in apps.</param>
    protected ListMemberAppsEndpointBase(
        ILogger logger, IDomainConfigurationProvider<TConfiguration> members, IAppLinkedConfigurationProvider<TConfiguration> links)
    {
        _logger = logger.ForOwner<ListMemberAppsEndpointBase<TConfiguration>>();
        _members = members;
        _links = links;
    }

    /// <summary>Gets the plural resource name of the domain, which the route and the policy are made of (such as <c>datasets</c>).</summary>
    protected abstract string ResourceName { get; }

    /// <summary>Gets the policy the route requires: the one that reads the thing.</summary>
    protected virtual string ReadPolicy => $"{ResourceName}:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get($"/{ResourceName}/{{Name}}/apps");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"List the apps one of the {ResourceName} is in";
            s.Description = "Returns the apps of the tenant the caller acts in that it is in, in name order; none when it is in no app.";
        });
        Description(x => x.WithTags(ResourceName));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(MemberAppsRequest req, CancellationToken ct)
    {
        var member = await AppMembers.Find(_members, _links.AppLinkKind, req.Name, _logger, ct).ConfigureAwait(false);
        if (!member.HasSucceeded(out var memberValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(member, HttpContext)).ConfigureAwait(false);
            return;
        }

        var apps = await _links.AppLinks.AppsOf(memberValue!, ct).ConfigureAwait(false);
        if (!apps.HasSucceeded(out var appsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(apps, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. appsValue!.Select(MemberAppResponse.From)], ct).ConfigureAwait(false);
    }
}
