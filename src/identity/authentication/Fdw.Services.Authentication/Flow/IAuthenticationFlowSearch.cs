using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Authentication.Flow;

/// <summary>Reads the sign-in flows a request selects, found by their names and their descriptions in the query that reads them (FDW-8147).</summary>
/// <remarks>
/// Declared here and not on <see cref="IAuthenticationFlowAdministration"/>: the search is a <see cref="DomainSearch"/>, and the data abstractions that declare it
/// reference the authentication abstractions.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthenticationFlowSearch
{
    /// <summary>Returns the configured flows the request selects, switched on or not, loaded or not, in name order.</summary>
    /// <param name="ids">The flows asked for by identity; empty for any.</param>
    /// <param name="search">The text looked for and how, as far as the <c>DescriptionSearchReach</c> setting reaches; null when the request searches nothing.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The flows with their descriptions; a failure when the flows, the search or a description of a flow found cannot be read.</returns>
    Task<Result<IReadOnlyList<AuthenticationFlowState>>> Get(
        IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken = default);
}
