using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The checks every endpoint runs before its handler (FDW-9707), each in the place its option states: FDW's permission check
/// (<see cref="PermissionClaimsEndpointCheck"/>, order 100), then the check of a request's declared targets
/// (<see cref="AuthorizationTargetEndpointCheck"/>, order 200). A host adds a check of its own as another option of this collection, in its own
/// assembly, with an order no other check states; the collection that configures FastEndpoints attaches the pre-processor of every check
/// <see cref="Ordered(ILogger{EndpointCheckTypes})"/> gives, so a check reaches every endpoint with no marker attribute, no scan and no list kept anywhere.
/// </summary>
[TypeCollection(typeof(EndpointCheckTypeBase), typeof(IEndpointCheckType), typeof(EndpointCheckTypes))]
public abstract partial class EndpointCheckTypes : TypeCollectionBase<EndpointCheckTypeBase, IEndpointCheckType>
{
    /// <summary>Gets every registered check in the order endpoints run it; see <see cref="Ordered(IReadOnlyCollection{IEndpointCheckType}, ILogger{EndpointCheckTypes})"/>.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The checks, lowest order first, or a failure whose Critical message says which check's order cannot be honoured.</returns>
    [ReturnsResultCodeRange(91001, 91002)]
    public static Result<IReadOnlyList<IEndpointCheckType>> Ordered(ILogger<EndpointCheckTypes> logger) => Ordered(All(), logger);

    /// <summary>
    /// Puts checks in the order endpoints run them, lowest first. A check that states no order (ENDPOINTCHECK 91001), or two checks that state the
    /// same order (91002), fail with a Critical message, so the host stops rather than run its checks in an order nobody chose.
    /// </summary>
    /// <param name="checks">The checks.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The checks, lowest order first, or a failure whose Critical message says which check's order cannot be honoured.</returns>
    [ReturnsResultCodeRange(91001, 91002)]
    public static Result<IReadOnlyList<IEndpointCheckType>> Ordered(IReadOnlyCollection<IEndpointCheckType> checks, ILogger<EndpointCheckTypes> logger)
    {
        EndpointCheckLog<EndpointCheckTypes>.Ordering(logger, checks.Count);

        var stated = new List<(int Order, IEndpointCheckType Check)>();
        foreach (var check in checks)
        {
            if (check.Order is not { } order)
            {
                return Failure.From(EndpointCheckLog<EndpointCheckTypes>.OrderMissing(logger, check.Name, check.GetType().Name));
            }

            stated.Add((order, check));
        }

        if (stated.GroupBy(entry => entry.Order).FirstOrDefault(same => same.Count() > 1) is { } collision)
        {
            return Failure.From(
                EndpointCheckLog<EndpointCheckTypes>.OrderCollision(logger, string.Join(", ", collision.Select(entry => entry.Check.Name)), collision.Key));
        }

        IReadOnlyList<IEndpointCheckType> ordered = [.. stated.OrderBy(entry => entry.Order).Select(entry => entry.Check)];
        EndpointCheckLog<EndpointCheckTypes>.Ordered(logger, string.Join(", ", ordered.Select(check => $"{check.Name} ({check.Order})")));
        return Result<IReadOnlyList<IEndpointCheckType>>.Succeeded(ordered);
    }
}
