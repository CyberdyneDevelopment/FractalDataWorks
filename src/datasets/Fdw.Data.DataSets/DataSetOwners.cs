using System;
using Fdw.Data.Options;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>Writes and reads the owner of a data set as a kind and an id (FDW-8784).</summary>
public static class DataSetOwners
{
    /// <summary>
    /// States the owner of a data set: the pair, and, in step with it, <see cref="IDataSetImplementationConfiguration.OwnerUserId"/> (the id when the kind is User, null
    /// otherwise) and the organization a list is narrowed by (the id when the kind is Organization, null otherwise, FDW-9999), so they cannot disagree. This is the one place they are
    /// written for a new owner.
    /// </summary>
    /// <param name="configuration">The data set.</param>
    /// <param name="owner">The owner.</param>
    public static void Set(IOwnedDataSetConfiguration configuration, DataSetOwner owner)
    {
        configuration.OwnerKind = owner.Kind;
        configuration.OwnerId = owner.Id;
        configuration.OwnerUserId = ReferenceEquals(DataOptionOwnerKinds.ByName(owner.Kind), DataOptionOwnerKinds.User) ? owner.Id : null;
        configuration.OrganizationId = ReferenceEquals(DataOptionOwnerKinds.ByName(owner.Kind), DataOptionOwnerKinds.Organization) ? owner.Id : null;
    }

    /// <summary>Carries the owner of one data set onto another: the pair, the older column and the organization as stored, so a kind move or a copy keeps who owns it.</summary>
    /// <param name="source">The data set the owner is read from.</param>
    /// <param name="target">The data set it is written onto.</param>
    public static void Carry(IDataSetImplementationConfiguration source, IDataSetImplementationConfiguration target)
    {
        target.OwnerUserId = source.OwnerUserId;
        target.OrganizationId = source.OrganizationId;
        if (source is IOwnedDataSetConfiguration read && target is IOwnedDataSetConfiguration written)
        {
            written.OwnerKind = read.OwnerKind;
            written.OwnerId = read.OwnerId;
        }
    }

    /// <summary>
    /// Gets who owns the data set, or null for a data set with no owner. A Simple, Compound, Federated or Graph data set answers the pair it stores; a variation answers
    /// its own columns: a Scoped variation a Workspace, a data view a User.
    /// </summary>
    /// <param name="configuration">The data set.</param>
    /// <returns>The owner; null when it has none.</returns>
    public static DataSetOwner? OwnerOrNone(this IDataSetImplementationConfiguration configuration)
        => configuration switch
        {
            IOwnedDataSetConfiguration { OwnerKind: { } kind, OwnerId: { } id } => new DataSetOwner(kind, id),
            IDataSetVariationImplementationConfiguration { OwnerWorkspaceId: { } workspace } => new DataSetOwner(DataOptionOwnerKinds.Workspace.Name, workspace),
            IDataSetVariationImplementationConfiguration { OwnerUserId: { } user } => new DataSetOwner(DataOptionOwnerKinds.User.Name, user),
            _ => null,
        };

    /// <summary>Gets the workspace that owns the data set, or null when its owner is not a workspace or it has none.</summary>
    /// <param name="configuration">The data set.</param>
    /// <returns>The workspace's id; null otherwise.</returns>
    public static Guid? WorkspaceOwnerOrNone(this IDataSetImplementationConfiguration configuration)
        => configuration.OwnerOrNone() is { } owner && ReferenceEquals(DataOptionOwnerKinds.ByName(owner.Kind), DataOptionOwnerKinds.Workspace) ? owner.Id : null;
}
