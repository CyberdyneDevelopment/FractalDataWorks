namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// The names a data gateway is asked for by (FDW-4395).
/// </summary>
/// <remarks>
/// Why a name at all: <see cref="IDataGatewayProvider.ByName"/> takes one, and the framework ships one gateway, "Main" (<c>MainDataGatewayImplementation</c>, the
/// <c>ServiceType</c> of the <c>dg.DataGateway</c> row), which <see cref="HostServices"/> hands out in the mode of the host's own services. No container or store declares a gateway: the gateway routes by the <c>DataStoreTarget</c> each
/// command carries. Before this constant every store typed the string, and nothing would catch a typo.
/// </remarks>
public static class DataGatewayNames
{
    /// <summary>The name of the data gateway this framework ships, the one every store reaches its data through.</summary>
    public const string Main = "Main";

    /// <summary>The same gateway for the host's own services: a store the host declares is reached as the caller, where <see cref="Main"/> refuses a person (FDW-10431).</summary>
    /// <remarks>
    /// Only for a service that takes the store from the host's configuration, never from a request, and that decides itself which rows the caller reaches: neither this
    /// gateway nor the configuration gateway behind it checks a permission, and a table without a security policy hides no row.
    /// </remarks>
    public const string HostServices = "HostServices";
}
