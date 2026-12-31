using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Claims.Abstractions;

/// <summary>A kind of authorization target (FDW-9711): how a value a request states is resolved into the values a detail type is matched against.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthorizationTargetKind : ITypeOption<int, IAuthorizationTargetKind>
{
    /// <summary>Resolves a value a request states into the values a detail of the declared type must reach.</summary>
    /// <param name="value">The value the request states.</param>
    /// <param name="services">The request's services, for a kind that looks the value up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolved values (every one must be reached), or a failure when the value cannot be resolved.</returns>
    Task<Result<IReadOnlyList<string>>> Resolve(string value, IServiceProvider services, CancellationToken cancellationToken = default);
}
