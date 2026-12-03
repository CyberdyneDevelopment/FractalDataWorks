using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Puts a newly made member somewhere, in the unit of work that makes it (FDW-3692).
/// </summary>
/// <remarks>
/// The service base cannot name where a member goes: that is the business of a domain above it (the workspaces domain places a data set
/// in its owner's default workspace). So the base asks, through this, at the one point every member is made, and the domain answers. The
/// placement runs inside the same unit as the member's own rows, so a placement that fails takes the member with it and nothing is
/// ever made unplaced. A placement that cannot place says why with a failed result; it never places the member somewhere it guessed.
/// Its pair is <see cref="Unplace"/>, which the base calls in the unit that deletes the member (FDW-8470).
/// </remarks>
public interface IConfigurationPlacement
{
    /// <summary>Places a member that was just made in <paramref name="unit"/>.</summary>
    /// <param name="request">What was made.</param>
    /// <param name="unit">The unit of work the member was made in; the placement writes into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure that stops the member being made.</returns>
    Task<IGenericResult> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Takes away every placement of a member that is being deleted in <paramref name="unit"/> (FDW-8470).</summary>
    /// <param name="request">What is being deleted.</param>
    /// <param name="unit">The unit of work that deletes the member; the unplacement writes into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success (also when the member had no placement), or the failure that stops the member being deleted.</returns>
    /// <remarks>
    /// What <see cref="Place"/> wrote in the unit that made the member, this takes away in the unit that deletes it, so a deleted member leaves
    /// nothing that still names it. It does not depend on whether members are placed now: a member placed while that was on is unplaced when it is off.
    /// </remarks>
    Task<IGenericResult> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
