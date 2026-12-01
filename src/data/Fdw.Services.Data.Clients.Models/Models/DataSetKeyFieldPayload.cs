namespace Fdw.Services.Data.Clients.Models;

/// <summary>
/// One key of a data set, as a create, an update or an answer states it (FDW-8042). The order of the list is the order of the keys.
/// </summary>
public sealed class DataSetKeyFieldPayload
{
    /// <summary>Gets or sets the name of the field the key is.</summary>
    public string KeyName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the key type: the name of a <c>KeyTypes</c> option whose <c>allowsDataSetKey</c> is true
    /// (<c>GET /type-collections/KeyTypes/values</c>). A new key states it; on an update a key the data set already has keeps its type when this
    /// is not sent. An answer always carries it.
    /// </summary>
    public string? KeyType { get; set; }
}
