using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data;

/// <summary>A data gateway that can serve the host's own services on a store the host declares.</summary>
/// <remarks>Asked for through <see cref="IDataGatewayProvider.ByName"/> with <see cref="DataGatewayNames.HostServices"/>, never by a cast in a caller.</remarks>
public interface IHostServiceGateway
{
    /// <summary>The same gateway, which reaches a store the host declares as the caller instead of refusing a caller that is not the system context.</summary>
    /// <returns>A gateway of its own; this one still refuses such a caller.</returns>
    IDataGateway ForHostServices();
}
