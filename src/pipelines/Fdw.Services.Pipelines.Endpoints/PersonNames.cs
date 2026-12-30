using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Reads the account names of the persons an answer carries the ids of, for a caller who may read users (FDW-8022).
/// </summary>
/// <remarks>
/// A person's name is the users domain's to show. The one policy the users read routes apply is asked once for the whole answer: a caller who does not pass it gets no name, and no user is read at all. The names of
/// the answer are then read in one read through the users domain's own provider; a read that fails is a fault and refuses the request with its own code, never a person who cannot be seen.
/// </remarks>
internal sealed class PersonNames
{
    // The policy the users read routes apply.
    private const string ReadPolicy = "users:read";

    private readonly IDomainRecordProvider<UserDomainConfiguration> _users;
    private readonly IAuthorizationService _authorization;
    private readonly ILogger<PersonNames> _logger;

    /// <summary>Initializes a new instance of the <see cref="PersonNames"/> class.</summary>
    /// <param name="users">Reads the user domain records (the users provider).</param>
    /// <param name="authorization">Asks whether the caller passes the users read policy.</param>
    /// <param name="logger">The logger of the calling endpoint.</param>
    public PersonNames(IDomainRecordProvider<UserDomainConfiguration> users, IAuthorizationService authorization, ILogger<PersonNames> logger)
    {
        _users = users;
        _authorization = authorization;
        _logger = logger;
    }

    /// <summary>Reads the names of the persons one answer carries.</summary>
    /// <param name="personIds">The persons; duplicates are asked once. With none, nothing is asked or read.</param>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lookup, or the coded refusal when the persons could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PersonNameLookup>> Read(IReadOnlyCollection<Guid> personIds, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (personIds.Count == 0)
            return Result<PersonNameLookup>.Succeeded(new PersonNameLookup(true, new Dictionary<Guid, string>()));

        var allowed = await _authorization.AuthorizeAsync(caller, null, ReadPolicy).ConfigureAwait(false);
        if (!allowed.Succeeded)
            return Result<PersonNameLookup>.Succeeded(new PersonNameLookup(false, new Dictionary<Guid, string>()));

        var found = await _users.Get(personIds.Distinct().ToArray(), cancellationToken).ConfigureAwait(false);
        if (found.IsCancelled)
        {
            // A caller who has gone away is a cancel, never a failure to read the persons; a cancel the caller did not make passes up as it is.
            cancellationToken.ThrowIfCancellationRequested();
            return found.PassUp<PersonNameLookup>();
        }

        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure.From([PipelinesAnswerLog<PersonNames>.PersonNamesNotRead(_logger), .. found.PassUp().Messages]);
        }

        return Result<PersonNameLookup>.Succeeded(new PersonNameLookup(true, users.ToDictionary(user => user.Id, user => user.Name)));
    }
}
