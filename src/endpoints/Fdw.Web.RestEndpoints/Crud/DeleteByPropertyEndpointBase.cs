using System;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Web.RestEndpoints.Crud;

/// <summary>
/// Generic base for DELETE-by-key endpoints. The key is bound from the route
/// (<c>{Key}</c>) via <see cref="ByPropertyRequest{TKey}"/>.
/// </summary>
/// <typeparam name="TResource">The resource type for identity/logging.</typeparam>
/// <typeparam name="TKey">The key type used for lookup.</typeparam>
public abstract class DeleteByPropertyEndpointBase<TResource, TKey>
    : CrudDeleteEndpointBase<ByPropertyRequest<TKey>>
    where TResource : class
    where TKey : notnull
{
    /// <summary>Initializes a new instance of the <see cref="DeleteByPropertyEndpointBase{TResource, TKey}"/> class.</summary>
    protected DeleteByPropertyEndpointBase(ILogger<DeleteByPropertyEndpointBase<TResource, TKey>> logger) : base(logger)
    {
    }

    /// <summary>Expression selecting the key property of <typeparamref name="TResource"/>.</summary>
    protected abstract Expression<Func<TResource, TKey>> KeySelector { get; }

    /// <summary>Default route binds <c>{Key}</c> from the URL.</summary>
    protected override string Route => $"/{ResourceName}/{{Key}}";

    /// <summary>Returns true if a resource with the given key exists.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<bool>> ExistsByKey(TKey key, CancellationToken ct);

    /// <summary>Performs the delete. The CrudDeleteEndpointBase pipeline already gated by ExistsByKey.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> DeleteByKey(TKey key, CancellationToken ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExistsForDelete(
        ByPropertyRequest<TKey> request, CancellationToken ct)
        => ExistsByKey(request.Key, ct);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> Delete(
        ByPropertyRequest<TKey> request, CancellationToken ct)
        => DeleteByKey(request.Key, ct);

    /// <inheritdoc/>
    protected override string GetResourceIdentifier(ByPropertyRequest<TKey> request)
        => request.Key.ToString() ?? string.Empty;
}
