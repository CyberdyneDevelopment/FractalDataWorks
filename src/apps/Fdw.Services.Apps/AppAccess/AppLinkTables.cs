namespace Fdw.Services.Apps;

/// <summary>Where the things each app holds are kept, and the apps each tenant has (FDW-10000).</summary>
/// <param name="DataStoreName">The data store the tables are in.</param>
/// <param name="PathName">The path (schema) of the tables.</param>
/// <param name="LinkTable">The table of the things each app holds.</param>
/// <param name="TenantTable">The table of the apps each tenant has.</param>
public sealed record AppLinkTables(string DataStoreName, string PathName, string LinkTable, string TenantTable);
