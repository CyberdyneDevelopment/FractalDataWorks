using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Models;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.Pagination;
using Fdw.Web.RestEndpoints.ErrorMapping;
using System;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Base endpoint for listing users, one page at a time in name order (FDW-951).
/// </summary>
/// <remarks>
/// A page is one read of the users domain table: the fields a list shows live on the domain row, so no
/// user's account is read to answer it. The one thing a list shows that the domain row does not hold is when
/// the person last signed in, which is read from the sign-in log for each user as the user is summarized
/// (FDW-2729). A user store that cannot be read fails the request with its
/// own status rather than answering an empty page: "the store could not be read" and "there are no
/// users" are opposite facts, and an empty 200 would say the second when only the first is true.
/// </remarks>
public abstract class ListUsersEndpointBase : CrudPageEndpointBase<UserDomainConfiguration, UserResponse>
{
    private readonly IUserConfigurationProvider _userProvider;
    private readonly ISignInLog _signIns;

    /// <summary>Initializes a new instance of the <see cref="ListUsersEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userProvider">Reads the page of users.</param>
    /// <param name="signIns">Reads when each user last signed in.</param>
    protected ListUsersEndpointBase(ILogger logger, IUserConfigurationProvider userProvider, ISignInLog signIns) : base(logger)
    {
        _userProvider = userProvider;
        _signIns = signIns;
    }

    /// <summary>Gets the user provider.</summary>
    protected IUserConfigurationProvider UserProvider => _userProvider;

    /// <summary>Gets the resource name used for the route and the default policy: <c>/users</c>, <c>users:read</c>.</summary>
    protected override string ResourceName => "users";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of users in name order. ?q= finds text in the username and the email; ?match= says how the text is compared; " +
        "?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    protected override Task<IGenericResult<ConfigurationPage<UserDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
        => _userProvider.Get(
            new DomainQuery(Search.IdFilter(nameof(UserDomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ct);

    /// <inheritdoc />
    protected override async Task<IGenericResult<UserResponse>> ToSummary(UserDomainConfiguration item, CancellationToken ct)
    {
        var signedIn = await _signIns.LastSignIns([item.Id], ct).ConfigureAwait(false);
        if (signedIn.IsFailure)
            return signedIn.ToNewResult<UserResponse>();

        var response = MapToResponse(item);

        // Absent from the log is "never signed in": the response carries no time, which a screen reads as never.
        response.LastLoginAt = signedIn.Value!.TryGetValue(item.Id, out var at) ? at : null;
        return GenericResult<UserResponse>.Success(response);
    }

    /// <summary>Maps a user, as the users domain table holds it, to its response.</summary>
    /// <param name="user">The user's domain record.</param>
    /// <returns>The response.</returns>
    protected abstract UserResponse MapToResponse(UserDomainConfiguration user);
}
