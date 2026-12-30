using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declares that a provider holds rows which refer to a member's child by the child's durable Id, and closes them in the unit of the write that
/// leaves the member without that child (FDW-8006).
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// <para>
/// Why here and not at each route: a member's children are retired and written again by every save of the member, and a child that is gone is
/// simply not written. Only the write path sees both halves, so it is the one place that knows what a write removed, whichever route made the
/// write. It reads nothing beforehand: the unit records, for the declared types only, the Id of each child the write retires and of each it
/// writes, and what was removed is the first without the second.
/// </para>
/// <para>
/// <see cref="Removed"/> is called once for each declared type that lost at least one child: after the member's rows are written (<c>Save</c>,
/// <c>Update</c> and <c>Create</c>, with a caller's unit or their own, a move to another implementation included) and after <c>Delete</c> has
/// retired them. A retire of a declared child that does not answer the child's Id fails the write, so a removal is never missed in silence.
/// A provider that does not declare this is written exactly as before.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfigurationChildRemovalObserver<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>The configuration types of the children whose removal this provider must hear of.</summary>
    IReadOnlyCollection<Type> ObservedChildTypes { get; }

    /// <summary>Closes, in <paramref name="unit"/>, what refers to children a member no longer holds.</summary>
    /// <param name="childType">The configuration type of the removed children, one of <see cref="ObservedChildTypes"/>.</param>
    /// <param name="childIds">The durable Ids of the removed children; never empty.</param>
    /// <param name="unit">The unit the write runs in; what is written here commits or rolls back with it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; otherwise the failure that stops the write: the unit rolls back, so nothing lands half.</returns>
    Task<Result> Removed(Type childType, IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
