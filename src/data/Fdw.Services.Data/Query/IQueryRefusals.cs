using Fdw.Results;

namespace Fdw.Web.RestEndpoints.Query;

/// <summary>Builds the refusal a caller is answered with when its query does not resolve.</summary>
/// <remarks>
/// The translation is the same for a data set and a configuration resource, but what a refusal is
/// called, and what it says about where it came from, belongs to the route: a data set's refusal
/// names the data set, a resource's names the resource.
/// </remarks>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IQueryRefusals
{
    /// <summary>Refuses a query, saying why.</summary>
    /// <typeparam name="T">The result type the refusal is returned as.</typeparam>
    /// <param name="reason">The first thing in the query that did not resolve.</param>
    /// <returns>The failure.</returns>
    Result<T> Invalid<T>(string reason);

    /// <summary>Refuses a query because of a failure received, which stays the refusal's cause.</summary>
    /// <typeparam name="T">The result type the refusal is returned as.</typeparam>
    /// <param name="reason">The first thing in the query that did not resolve.</param>
    /// <param name="cause">The failure received.</param>
    /// <returns>The failure: the route's own refusal, then the cause's messages.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsCodesOfArgument(nameof(cause))]
    Result<T> Invalid<T>(string reason, Result cause);
}
