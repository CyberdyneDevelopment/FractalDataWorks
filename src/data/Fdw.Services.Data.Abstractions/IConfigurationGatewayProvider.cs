using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Holds the configuration gateways and hands back the one operating on a named connection.
/// </summary>
/// <remarks>
/// Configuration gateways differ only by the connection they read and write. A domain names the
/// connection its rows live on through its collection's <c>ConfigurationConnection</c> and asks here
/// for the gateway onto it.
/// <para>
/// Selection happens at resolve time rather than through a DI key because
/// <c>PlatformServices.&lt;Domain&gt;.ConfigurationConnectionName</c> is settable by a host; a key is
/// fixed when the container is built.
/// </para>
/// <para>
/// <see cref="Get"/> is synchronous, unlike every other domain provider: a configuration gateway is
/// not a row to be read, it is what reads rows.
/// </para>
/// </remarks>
public interface IConfigurationGatewayProvider
{
    /// <summary>
    /// Gets the most keys one statement carries when configuration rows are read by the keys of the rows above them, and so the size of
    /// the chunks a larger set is read in (FDW-4254).
    /// </summary>
    /// <remarks>
    /// Declared once, as a setting on the configuration gateway collection with its default there, and changed by a host at registration.
    /// It is a number of requests against a number of keys: a read of a set makes one statement per table per level for each chunk, so a
    /// larger value makes fewer requests. Registration refuses a value below one.
    /// </remarks>
    int KeyChunkSize { get; }

    /// <summary>Gets the gateway onto <paramref name="connectionName"/>.</summary>
    /// <param name="connectionName">The configuration connection, e.g. <c>PlatformConfiguration</c>.</param>
    /// <returns>The gateway, or a failure naming the connections that are registered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result<IConfigurationGateway> Get(string connectionName);

    /// <summary>Adds <paramref name="gateway"/> under the connection it reports.</summary>
    /// <param name="gateway">The gateway to add.</param>
    /// <returns>Success, or a failure when the gateway names no connection or one is already held for it.</returns>
    /// <remarks>
    /// The connection is taken from <see cref="IConfigurationGateway.ConnectionName"/> rather than
    /// supplied alongside, so the name a gateway is filed under and the connection it actually opened
    /// can never disagree.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(40000, 49999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result Register(IConfigurationGateway gateway);
}
