using System;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// A data set that stores its owner as a kind and an id (FDW-8784): Simple, Compound, Federated and Graph. A variation does not: its owner columns are its
/// kind (a workspace for a Scoped variation, a user for a data view), and <see cref="DataSetOwners.OwnerOrNone"/> answers them in the same shape.
/// </summary>
/// <remarks>
/// <see cref="OwnerKind"/> is a name in the <c>DataOptionOwnerKinds</c> collection that serves data sets (User, Workspace or Organization); both members are null
/// for a data set with no owner (every data set made before FDW-4346). <see cref="IDataSetImplementationConfiguration.OwnerUserId"/> stays, written with the pair
/// by <see cref="DataSetOwners.Set"/>, until a later change drops its column.
/// </remarks>
public interface IOwnedDataSetConfiguration : IDataSetImplementationConfiguration
{
    /// <summary>Gets or sets the kind of owner, a name in the DataOptionOwnerKinds collection; null for a data set with no owner. Set with <see cref="OwnerId"/>.</summary>
    string? OwnerKind { get; set; }

    /// <summary>Gets or sets the logical id of the owning user, workspace or organization; null for a data set with no owner. Set with <see cref="OwnerKind"/>.</summary>
    Guid? OwnerId { get; set; }
}
