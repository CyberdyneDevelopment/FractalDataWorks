using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Claims.Abstractions;

/// <summary>Base class for the kinds of authorization target. The kind's name, as <see cref="AuthorizationTargetAttribute.Kind"/> states it, is <see cref="TypeOptionBase{TKey,T}.Name"/>.</summary>
public abstract class AuthorizationTargetKindBase : TypeOptionBase<AuthorizationTargetKindBase>, IAuthorizationTargetKind
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationTargetKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    protected AuthorizationTargetKindBase(string name) : base(name) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IReadOnlyList<string>>> Resolve(string value, IServiceProvider services, CancellationToken cancellationToken = default);
}
