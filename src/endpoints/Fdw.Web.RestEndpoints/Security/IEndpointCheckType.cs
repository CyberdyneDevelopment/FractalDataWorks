using FastEndpoints;
using Fdw.Collections;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// A check every endpoint runs before its handler (FDW-9707): its name, the place it takes among the checks, and the FastEndpoints pre-processor
/// it attaches. FDW declares its own in <see cref="EndpointCheckTypes"/>; a host adds its own as another option of that collection.
/// </summary>
public interface IEndpointCheckType : ITypeOption<int, IEndpointCheckType>
{
    /// <summary>
    /// Gets the place the check takes: checks run from the lowest order to the highest. Null is a check that states none, which
    /// <see cref="EndpointCheckTypes.Ordered(Microsoft.Extensions.Logging.ILogger{EndpointCheckTypes})"/> refuses.
    /// </summary>
    int? Order { get; }

    /// <summary>Creates the pre-processor this check attaches to an endpoint.</summary>
    /// <returns>The pre-processor; it is stateless and takes what it needs from the request's services.</returns>
    IGlobalPreProcessor CreatePreProcessor();
}
