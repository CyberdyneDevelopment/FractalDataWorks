namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Gives an abstract data store a connection, which makes it real in place under the same Id (FDW-8723).
/// </summary>
public class ConnectDataStoreRequest
{
    /// <summary>Gets or sets the abstract data store, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the connection the store is to be reached through.</summary>
    public string ConnectionName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the data store type the store becomes, one its connection offers. Left out, it becomes the first type the connection offers, as a
    /// data store created on that connection does.
    /// </summary>
    public string? StoreType { get; set; }
}
