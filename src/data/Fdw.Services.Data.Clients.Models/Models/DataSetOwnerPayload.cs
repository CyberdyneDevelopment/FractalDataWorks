using System;

namespace Fdw.Services.Data.Clients.Models;

/// <summary>Who owns a data set (FDW-8784): a kind and an id, stated the way a data configuration rule states its owner.</summary>
public sealed class DataSetOwnerPayload
{
    /// <summary>Gets or sets the kind of owner: User, Workspace or Organization (a DataOptionOwnerKinds name that serves data sets).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the owner's logical id: the user, workspace or organization.</summary>
    public Guid Id { get; set; }
}
