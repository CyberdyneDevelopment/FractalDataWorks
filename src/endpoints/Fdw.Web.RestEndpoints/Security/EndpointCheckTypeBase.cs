using FastEndpoints;
using Fdw.Collections;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>Base class for the checks every endpoint runs before its handler (FDW-9707). The check's name is <see cref="TypeOptionBase{TKey,T}.Name"/>.</summary>
public abstract class EndpointCheckTypeBase : TypeOptionBase<EndpointCheckTypeBase>, IEndpointCheckType
{
    /// <summary>Initializes a new instance of the <see cref="EndpointCheckTypeBase"/> class.</summary>
    /// <param name="name">The check's name.</param>
    /// <param name="order">The place the check takes among the checks, lowest first; two checks never state the same one.</param>
    protected EndpointCheckTypeBase(string name, int? order) : base(name)
    {
        Order = order;
    }

    /// <inheritdoc />
    public int? Order { get; }

    /// <inheritdoc />
    public abstract IGlobalPreProcessor CreatePreProcessor();
}
