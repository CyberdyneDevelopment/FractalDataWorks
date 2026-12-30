using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Claims.Abstractions;

/// <summary>The kind whose resolved value is the value itself: the property is matched as it is.</summary>
[TypeOption(typeof(AuthorizationTargetKinds), "value")]
public sealed class ValueAuthorizationTargetKind : AuthorizationTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ValueAuthorizationTargetKind"/> class.</summary>
    public ValueAuthorizationTargetKind() : base("value") { }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<IReadOnlyList<string>>> Resolve(string value, IServiceProvider services, CancellationToken cancellationToken = default)
        => Task.FromResult(Result<IReadOnlyList<string>>.Succeeded([value]));
}
