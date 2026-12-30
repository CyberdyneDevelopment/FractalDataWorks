using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Data.Abstractions;

/// <summary>Reads one page of a domain's members, composed whole, chosen by a query on the domain table (FDW-8146).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// The query filters, searches, orders and pages the domain table as <see cref="IDomainRecordProvider{TDomain}"/>'s does, and its filter and ordering name
/// fields of the domain record; the members of the page are then composed as <see cref="IDomainConfigurationProvider{TImplementationConfiguration}"/>
/// composes them. A domain that declares what its list searches reads each member's own description in the query that reads its row.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDomainMemberPageProvider<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets one page of the members a query selects, composed.</summary>
    /// <param name="query">Which members, searched how, in what order, which page, and whether a total is wanted.</param>
    /// <param name="levels">How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">What the read does beyond its rows: <see cref="ConfigurationReadOptions.Whole"/> fills the members another domain supplies,
    /// <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> leaves them as their own rows hold them, so no description is read.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>
    /// The page, composed before it is answered; a total only when the query asked for one, counted after the members are read. A failure when the query
    /// is not valid, a member of the page cannot be composed, a description of a member of the page cannot be read, or a current member of the page has no
    /// implementation row. A member deleted while the page was read is left out and is not counted. The one row read past the page, to learn that another
    /// follows, is neither composed nor checked.
    /// </returns>
    Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken ct = default);
}
