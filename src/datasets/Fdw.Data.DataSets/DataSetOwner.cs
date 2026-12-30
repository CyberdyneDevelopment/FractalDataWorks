using System;
using Fdw.Data.Options;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>Who owns a data set: a kind (a name in the DataOptionOwnerKinds collection) and the owner's logical id (FDW-8784).</summary>
/// <param name="Kind">The kind of owner.</param>
/// <param name="Id">The owner's logical id.</param>
public sealed record DataSetOwner(string Kind, Guid Id)
{
    /// <summary>Gets the owner that is a user.</summary>
    /// <param name="userId">The user's logical id.</param>
    /// <returns>The owner, of kind User.</returns>
    public static DataSetOwner OfUser(Guid userId) => new(DataOptionOwnerKinds.User.Name, userId);
}
