namespace Fdw.Services.Apps;

/// <summary>Where the lists of who has which app are kept (FDW-9996).</summary>
/// <param name="DataStoreName">The data store the tables are in.</param>
/// <param name="PathName">The path (schema) of the tables.</param>
/// <param name="TenantTable">The table of the apps each tenant has.</param>
/// <param name="RemovalTable">The table of the apps organizations took away from what their tenant has.</param>
public sealed record AppAccessTables(string DataStoreName, string PathName, string TenantTable, string RemovalTable);
