using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Links;

/// <summary>
/// Answers for the link target kinds of the package that owns them (FDW-8979): the names of the kinds it knows, and whether a target of one of them is there.
/// </summary>
/// <remarks>
/// <para>
/// The record layer must not reach the configuration database, so a data set, a workspace or a data store is checked by the package that owns it, and the store
/// composes the connection's own targets with every source registered. A kind is answered by one place: a kind two sources claim, or a source claims
/// that the connection answers, is refused with <c>DocumentLinkTargetKindClaimedTwice</c>, never merged.
/// </para>
/// <para>
/// A source that cannot tell returns its own failure, which the link rule passes up unchanged; it never answers that a target is there because it could not
/// read.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ILinkTargetSource
{
    /// <summary>Gets the target kinds this source answers for, each as its owner's <see cref="DocumentLinkTargetKinds"/> option names it.</summary>
    IReadOnlyList<string> Kinds { get; }

    /// <summary>Says whether a target is there for an organization.</summary>
    /// <param name="tenantId">The tenant of the organization: a target of another tenant is not there.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="targetKind">The target kind, one of <see cref="Kinds"/>.</param>
    /// <param name="targetId">The target's public id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the target is there and current, false when it is not, or the source's own failure when it could not tell.</returns>
    Task<Result<bool>> Exists(Guid tenantId, Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default);
}
