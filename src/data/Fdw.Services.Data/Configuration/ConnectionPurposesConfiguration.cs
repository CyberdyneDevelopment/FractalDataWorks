using System.Collections.Generic;

namespace Fdw.Services.Data.Configuration;

/// <summary>
/// The purposes the host's declared connections serve (FDW-10425), as its <c>configurationSchema.json</c> states them:
/// <c>"ConnectionPurposes": { "DocumentRecords": [ "..." ] }</c>.
/// </summary>
/// <remarks>
/// Each value is the <c>Name</c> of a connection the same file declares under <c>Connections</c>. A connection that is not listed for a purpose does not serve it.
/// </remarks>
public sealed class ConnectionPurposesConfiguration
{
    /// <summary>Gets or sets the declared connections that keep organizations' document records.</summary>
    public IList<string>? DocumentRecords { get; set; }
}
