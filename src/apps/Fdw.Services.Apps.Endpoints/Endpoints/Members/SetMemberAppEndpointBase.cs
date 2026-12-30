using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Services.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Puts one thing of a domain in an app, or takes it out of one: <c>PATCH /{ResourceName}/{Name}/apps/{App}</c> (FDW-10001).</summary>
/// <typeparam name="TConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// The caller holds the right that changes the thing and can see it; the app is one the tenant they act in has. Putting a thing in an app it is in already, and taking it out of one it is
/// not in, change nothing and answer as if they had. The answer is the apps the thing is in afterwards.
/// </remarks>
public abstract class SetMemberAppEndpointBase<TConfiguration> : Endpoint<SetMemberAppRequest, List<MemberAppResponse>>
    where TConfiguration : IImplementationConfiguration
{
    private readonly IDomainConfigurationProvider<TConfiguration> _members;
    private readonly IAppLinkedConfigurationProvider<TConfiguration> _links;
    private readonly ILogger<SetMemberAppEndpointBase<TConfiguration>> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetMemberAppEndpointBase{TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="members">Reads the thing: the provider of its domain.</param>
    /// <param name="links">Holds the thing's app links: the same provider, whose members can be put in apps.</param>
    protected SetMemberAppEndpointBase(
        ILogger logger, IDomainConfigurationProvider<TConfiguration> members, IAppLinkedConfigurationProvider<TConfiguration> links)
    {
        _logger = logger.ForOwner<SetMemberAppEndpointBase<TConfiguration>>();
        _members = members;
        _links = links;
    }

    /// <summary>Gets the plural resource name of the domain, which the route and the policy are made of (such as <c>datasets</c>).</summary>
    protected abstract string ResourceName { get; }

    /// <summary>Gets the policy the route requires: the one that changes the thing.</summary>
    protected virtual string WritePolicy => $"{ResourceName}:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Patch($"/{ResourceName}/{{Name}}/apps/{{App}}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Put one of the {ResourceName} in an app, or take it out";
            s.Description = "enabled true puts it in the app, false takes it out; the app is found by its name or its slug. An app the caller's tenant does not have is refused. Returns the apps it is in afterwards.";
        });
        Description(x => x.WithTags(ResourceName));
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SetMemberAppRequest req, CancellationToken ct)
    {
        if (req.Enabled is not { } enabled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                Failure.From(AppEndpointLog<SetMemberAppEndpointBase<TConfiguration>>.MemberEnabledRequired(_logger, _links.AppLinkKind, req.Name, req.App)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var member = await AppMembers.Find(_members, _links.AppLinkKind, req.Name, _logger, ct).ConfigureAwait(false);
        if (!member.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(member, HttpContext)).ConfigureAwait(false);
            return;
        }

        // The read above can be of a member another host has since made again, so the link is written on the member as the store holds it (FDW-10293).
        AppLinkRequest? linked = null;
        var set = await _links.WriteHolding(
            req.Name,
            async (id, name, unit) =>
            {
                linked = new AppLinkRequest(_links.AppLinkKind, id, name);
                return enabled
                    ? await _links.AppLinks.Attach(linked, req.App, unit, ct).ConfigureAwait(false)
                    : await _links.AppLinks.Detach(linked, req.App, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false);
        if (set.IsFailure || set.IsCancelled || linked is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                set.IsFailure || set.IsCancelled ? set.PassUp() : Failure.From(AppEndpointLog<SetMemberAppEndpointBase<TConfiguration>>.MemberNotFound(_logger, _links.AppLinkKind, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var apps = await _links.AppLinks.AppsOf(linked, ct).ConfigureAwait(false);
        if (!apps.HasSucceeded(out var appsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(apps, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. appsValue!.Select(MemberAppResponse.From)], ct).ConfigureAwait(false);
    }
}
