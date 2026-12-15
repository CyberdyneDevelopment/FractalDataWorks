namespace Fdw.Services.Configuration;

/// <summary>
/// Where a configuration provider's rows live: the configuration connection and the schema in it. A provider whose place is stated by a row of the store is given the read of
/// the place, not the place, so that resolving the provider reads nothing (FDW-9172, h925).
/// </summary>
/// <param name="DataStoreName">The configuration connection the rows live on.</param>
/// <param name="PathName">The schema the rows live in.</param>
public sealed record ConfigurationPlace(string DataStoreName, string PathName);
