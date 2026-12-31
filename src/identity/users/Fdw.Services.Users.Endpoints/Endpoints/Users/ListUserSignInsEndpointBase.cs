using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Users.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Services.Users.Abstractions;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Generic base endpoint listing an account's sign-ins, newest first: when, through which service and flow, and from where (FDW-2729).
/// </summary>
/// <remarks>
/// Who may read them is <see cref="AccountAuthority.ReadsSignIns"/>: the account itself, its home-tenant administrator, or a platform
/// administrator. A page asks for one row more than it returns, which is how it knows whether older sign-ins follow without counting the log.
/// A skip below zero, or a take outside 1 to the configured most (<see cref="UserSignInPaging.MaxTake"/>, FDW-7103), is refused and not corrected; a request
/// that states no take gets the configured default.
/// </remarks>
public abstract class ListUserSignInsEndpointBase : Endpoint<ListUserSignInsRequest, SignInPageResponse>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ISignInLog _signIns;
    private readonly ILogger<ListUserSignInsEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="ListUserSignInsEndpointBase"/> class.</summary>
    protected ListUserSignInsEndpointBase(ILogger<ListUserSignInsEndpointBase> logger, IUserConfigurationProvider userProvider, ISignInLog signIns)
    {
        _logger = logger;
        _userProvider = userProvider;
        _signIns = signIns;
    }

    /// <remarks>
    /// No permission policy: a person reads their own sign-ins, and a member holds no users:read. Who may read whose is
    /// <see cref="AccountAuthority.ReadsSignIns"/>, which the handler asks.
    /// </remarks>
    /// <inheritdoc />
    public override void Configure()
    {
        Get("/users/{IdOrName}/sign-ins");
        Summary(s =>
        {
            s.Summary = "List an account's sign-ins";
            s.Description = "Newest first: when, the service and flow, the address, the browser and the operating system. A key request is a sign-in too.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(ListUserSignInsRequest req, CancellationToken ct)
    {
        // Why the page sizes are resolved here: they are the host's configuration, registered by the users option (FDW-7103), and the constructor of every
        // concrete endpoint stays as it is.
        var paging = Resolve<UserSignInPaging>();
        var take = req.Take ?? paging.DefaultTake;
        if (req.Skip < 0 || take < 1 || take > paging.MaxTake)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ListUserSignInsEndpointBase>.ListUserSignInsPagingInvalid(_logger, req.Skip, take, paging.MaxTake)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var userResult = await UserRouteTarget
            .Resolve(_userProvider, User, req.IdOrName, _logger, ct).ConfigureAwait(false);

        if (!userResult.HasSucceeded(out var userResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (userResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ListUserSignInsEndpointBase>.ListUserSignInsUserNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var user = userResultValue;

        if (!AccountAuthority.ReadsSignIns(User, user, Resolve<ISystemRoleConfiguration>()))
        {
            UserEndpointLog<ListUserSignInsEndpointBase>.SignInsNotPermitted(_logger, req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(UserEndpointLog<ListUserSignInsEndpointBase>.ListUserSignInsForbidden(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await _signIns.SignIns(user.Id, req.Skip, take + 1, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(read, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        var page = readValue!.Take(take).ToList();
        UserEndpointLog<ListUserSignInsEndpointBase>.SignInsListed(_logger, user.Id.ToString("D"), page.Count);

        await Send.OkAsync(new SignInPageResponse
        {
            Skip = req.Skip,
            Take = take,
            HasMore = readValue!.Count > take,
            Items = page.Select(sign => new SignInResponse
            {
                SignedInAt = sign.SignedInAt,
                ServiceName = sign.ServiceName,
                FlowName = sign.FlowName,
                IpAddress = sign.IpAddress,
                Browser = sign.Browser,
                OperatingSystem = sign.OperatingSystem,
                UserAgent = sign.UserAgent,
            }).ToList(),
        }, ct).ConfigureAwait(false);
    }
}
